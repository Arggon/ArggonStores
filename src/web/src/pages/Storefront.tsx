import { startTransition, useDeferredValue, useEffect, useMemo, useState } from 'react';
import { useParams } from 'react-router-dom';
import {
  useCreateStorefrontOrder,
  useCreateStorefrontOrderPaymentPreference,
  useStorefrontProducts,
  useUpsertStorefrontCart,
} from '../hooks/useStorefront';
import { ApiError, publicApiClient, publicPostWithHeaders, publicGetWithHeaders } from '../services/api';
import type {
  CreateStoreOrderRequest,
  FulfillmentMethod,
  StoreCartLine,
  StorefrontOrder,
  StorefrontProduct,
} from '../types/storefront';
import { formatMoney } from '../utils/money';

const getCartStorageKey = (subdomain?: string) =>
  subdomain ? `storefront_cart_${subdomain}` : 'storefront_cart_v1';

interface CheckoutFormState {
  customerName: string;
  customerEmail: string;
  customerPhone: string;
  fulfillmentMethod: FulfillmentMethod;
  shippingAddressLine1: string;
  shippingAddressLine2: string;
  city: string;
  stateOrProvince: string;
  postalCode: string;
  notes: string;
}

function getStepForProduct(product: StorefrontProduct) {
  return product.unitType === 'Weight' ? 0.5 : 1;
}

function roundQuantity(value: number, step: number) {
  const normalized = Math.max(step, value);
  return Number((Math.round(normalized / step) * step).toFixed(3));
}

function calculateCartTotals(items: StoreCartLine[]) {
  const subTotal = items.reduce((sum, item) => sum + item.product.price * item.quantity, 0);
  const taxTotal = items.reduce(
    (sum, item) => sum + item.product.price * item.quantity * item.product.taxRate,
    0,
  );

  return {
    subTotal,
    taxTotal,
    total: subTotal + taxTotal,
  };
}

export default function Storefront() {
  const { subdomain } = useParams();
  const cartStorageKey = getCartStorageKey(subdomain);
  const [search, setSearch] = useState('');
  const [cartItems, setCartItems] = useState<StoreCartLine[]>([]);
  const [checkoutState, setCheckoutState] = useState<CheckoutFormState>({
    customerName: '',
    customerEmail: '',
    customerPhone: '',
    fulfillmentMethod: 'Delivery',
    shippingAddressLine1: '',
    shippingAddressLine2: '',
    city: '',
    stateOrProvince: '',
    postalCode: '',
    notes: '',
  });
  const [checkoutError, setCheckoutError] = useState<string | null>(null);
  const [completedOrder, setCompletedOrder] = useState<StorefrontOrder | null>(null);

  const [returningFromPayment, setReturningFromPayment] = useState(false);
  const [isRedirecting, setIsRedirecting] = useState(false);

  const deferredSearch = useDeferredValue(search.trim());
  const { data, isLoading, isError } = useStorefrontProducts({
    search: deferredSearch || undefined,
    page: 1,
    pageSize: 24,
  }, subdomain);
  const upsertCart = useUpsertStorefrontCart(subdomain);
  const createOrder = useCreateStorefrontOrder(subdomain);
  const createPaymentPreference = useCreateStorefrontOrderPaymentPreference();

  useEffect(() => {
    const params = new URLSearchParams(window.location.search);
    const orderId = params.get('orderId');
    const paymentStatus = params.get('paymentStatus');
    if (orderId && paymentStatus) {
      setReturningFromPayment(true);
      void (async () => {
        const token = localStorage.getItem('storefront_order_token');
        if (!token) {
          setCheckoutError('No se encontró el token del pedido para consultar su estado.');
          setReturningFromPayment(false);
          return;
        }

        try {
          const order = await publicGetWithHeaders<StorefrontOrder>(
            '/storefront/orders/status',
            { 'X-Order-Token': token },
          );
          setCompletedOrder(order);
          localStorage.removeItem('storefront_order_token');
        } catch (error) {
          setCheckoutError(
            error instanceof ApiError ? error.message : 'No se pudo consultar el estado del pedido.',
          );
        } finally {
          setReturningFromPayment(false);
          window.history.replaceState({}, '', window.location.pathname);
        }
      })();
    }
  }, []);

  useEffect(() => {
    try {
      const stored = localStorage.getItem(cartStorageKey);
      if (!stored) return;

      const parsed = JSON.parse(stored) as StoreCartLine[];
      setCartItems(parsed);
    } catch {
      localStorage.removeItem(cartStorageKey);
    }
  }, [cartStorageKey]);

  useEffect(() => {
    localStorage.setItem(cartStorageKey, JSON.stringify(cartItems));
  }, [cartItems, cartStorageKey]);

  const totals = useMemo(() => calculateCartTotals(cartItems), [cartItems]);

  const addToCart = (product: StorefrontProduct) => {
    const step = getStepForProduct(product);

    startTransition(() => {
      setCartItems((current) => {
        const existingIndex = current.findIndex((item) => item.product.id === product.id);
        if (existingIndex === -1) {
          return [...current, { product, quantity: step }];
        }

        return current.map((item, index) =>
          index === existingIndex
            ? { ...item, quantity: roundQuantity(item.quantity + step, step) }
            : item,
        );
      });
    });
  };

  const updateQuantity = (productId: string, quantity: number) => {
    startTransition(() => {
      setCartItems((current) =>
        current
          .map((item) =>
            item.product.id === productId
              ? {
                  ...item,
                  quantity: roundQuantity(quantity, getStepForProduct(item.product)),
                }
              : item,
          )
          .filter((item) => item.quantity > 0),
      );
    });
  };

  const removeFromCart = (productId: string) => {
    startTransition(() => {
      setCartItems((current) => current.filter((item) => item.product.id !== productId));
    });
  };

  const handleCheckoutFieldChange = <K extends keyof CheckoutFormState>(
    key: K,
    value: CheckoutFormState[K],
  ) => {
    setCheckoutState((current) => ({ ...current, [key]: value }));
  };

  const handleSubmitOrder = async () => {
    setCheckoutError(null);

    if (cartItems.length === 0) {
setCheckoutError('Agrega al menos un producto antes de crear un pedido.');
      return;
    }

    if (!checkoutState.customerName.trim() || !checkoutState.customerEmail.trim()) {
      setCheckoutError('El nombre y email del cliente son requeridos.');
      return;
    }

    if (
      checkoutState.fulfillmentMethod === 'Delivery' &&
      (!checkoutState.shippingAddressLine1.trim() ||
        !checkoutState.city.trim() ||
        !checkoutState.stateOrProvince.trim())
    ) {
      setCheckoutError('Los pedidos con delivery requieren dirección, ciudad y provincia.');
      return;
    }

    try {
      const cart = await upsertCart.mutateAsync({
        customerEmail: checkoutState.customerEmail.trim(),
        items: cartItems.map((item) => ({
          productId: item.product.id,
          quantity: item.quantity,
        })),
      });

      const payload: CreateStoreOrderRequest = {
        cartId: cart.id,
        customerName: checkoutState.customerName.trim(),
        customerEmail: checkoutState.customerEmail.trim(),
        customerPhone: checkoutState.customerPhone.trim() || undefined,
        fulfillmentMethod: checkoutState.fulfillmentMethod,
        shippingAddressLine1: checkoutState.shippingAddressLine1.trim() || undefined,
        shippingAddressLine2: checkoutState.shippingAddressLine2.trim() || undefined,
        city: checkoutState.city.trim() || undefined,
        stateOrProvince: checkoutState.stateOrProvince.trim() || undefined,
        postalCode: checkoutState.postalCode.trim() || undefined,
        notes: checkoutState.notes.trim() || undefined,
      };

      const order = await createOrder.mutateAsync(payload);
      setCompletedOrder(order);
      setCartItems([]);
      localStorage.removeItem(cartStorageKey);
    } catch (error) {
      setCheckoutError(
        error instanceof ApiError ? error.message : 'Unexpected error while creating the order.',
      );
    }
  };

  const handlePayNow = async () => {
    if (!completedOrder) return;
    setCheckoutError(null);
    setIsRedirecting(true);
    localStorage.setItem('storefront_order_token', completedOrder.orderToken || '');
    
    try {
      const token = completedOrder.orderToken;
      const response = await createPaymentPreference.mutateAsync({ orderId: completedOrder.id, token });
      if (response.init_point) {
        window.location.href = response.init_point;
      } else {
        setCheckoutError('No se pudo obtener el link de pago.');
        setIsRedirecting(false);
      }
    } catch (error) {
      setCheckoutError(
        error instanceof ApiError ? error.message : 'Error inesperado al iniciar el pago.',
      );
      setIsRedirecting(false);
    }
  };

  if (completedOrder) {
    const isPendingPayment = completedOrder.paymentStatus === 'Pending';
    
    return (
      <div id="page-storefront" className="min-h-screen bg-[radial-gradient(circle_at_top_left,_rgba(0,91,191,0.14),_transparent_28%),linear-gradient(180deg,_#f7f9fb_0%,_#eef3f8_100%)] px-4 py-10 text-on-surface">
        <div className="mx-auto max-w-3xl rounded-[2rem] border border-outline-variant/30 bg-surface-container-lowest p-8 shadow-[0_24px_60px_rgba(15,23,42,0.08)]">
          <p className="text-sm font-semibold uppercase tracking-[0.24em] text-primary">
            {returningFromPayment ? 'Estado del Pedido' : 'Pedido Creado'}
          </p>
          <h1 className="mt-3 text-4xl font-headline font-extrabold">
            {returningFromPayment && completedOrder.paymentStatus === 'Paid'
              ? 'Orden Pagada. ¡Gracias!'
              : returningFromPayment && completedOrder.paymentStatus === 'Failed'
                ? 'Pago Fallido.'
                : 'Tu pedido está en espera de pago.'}
          </h1>
          <p className="mt-4 max-w-2xl text-on-surface-variant">
            {returningFromPayment && completedOrder.paymentStatus === 'Paid'
              ? 'Tu pago ha sido procesado exitosamente y tu pedido está siendo preparado.'
              : returningFromPayment && completedOrder.paymentStatus === 'Failed'
                ? 'Hubo un problema procesando tu pago. Por favor intenta de nuevo.'
                : 'Puedes proceder al pago de tu pedido ahora mismo a través de Mercado Pago.'}
          </p>

          <div className="mt-8 grid gap-4 rounded-3xl bg-surface p-6 md:grid-cols-2">
            <div>
              <p className="text-xs uppercase tracking-[0.2em] text-on-surface-variant">Pedido</p>
              <p className="mt-1 text-sm font-semibold">{completedOrder.id.slice(0, 8)}</p>
            </div>
            <div>
              <p className="text-xs uppercase tracking-[0.2em] text-on-surface-variant">Total</p>
              <p className="mt-1 text-sm font-semibold">{formatMoney(completedOrder.total)}</p>
            </div>
            <div>
              <p className="text-xs uppercase tracking-[0.2em] text-on-surface-variant">Estado</p>
              <p className="mt-1 text-sm font-semibold">{completedOrder.status}</p>
            </div>
            <div>
              <p className="text-xs uppercase tracking-[0.2em] text-on-surface-variant">Pago</p>
              <p className="mt-1 text-sm font-semibold text-secondary">{completedOrder.paymentStatus}</p>
            </div>
          </div>

          {checkoutError && (
            <p className="mt-4 rounded-2xl bg-error/10 px-4 py-3 text-sm text-error">{checkoutError}</p>
          )}

          <div className="mt-8 flex flex-col gap-4 sm:flex-row">
            {isPendingPayment && (
              <button
                type="button"
                onClick={() => void handlePayNow()}
                disabled={isRedirecting}
                className="rounded-full bg-primary px-6 py-3 text-sm font-semibold text-on-primary transition-transform hover:-translate-y-0.5 disabled:cursor-not-allowed disabled:opacity-60 disabled:hover:translate-y-0"
              >
                {isRedirecting ? 'Redirigiendo a Mercado Pago...' : 'Pagar Ahora'}
              </button>
            )}
            
            <button
              type="button"
              onClick={() => {
                setCompletedOrder(null);
                setReturningFromPayment(false);
                window.history.replaceState({}, '', window.location.pathname);
              }}
              className="rounded-full border border-outline-variant/40 bg-surface px-6 py-3 text-sm font-semibold transition-colors hover:bg-surface-container-low"
            >
              Crear Otro Pedido
            </button>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div id="page-storefront" className="min-h-screen bg-[radial-gradient(circle_at_top_left,_rgba(0,91,191,0.14),_transparent_28%),linear-gradient(180deg,_#f7f9fb_0%,_#eef3f8_100%)] text-on-surface">
      <div className="mx-auto flex max-w-7xl flex-col gap-8 px-4 py-8 lg:flex-row">
        <section className="flex-1">
          <div className="overflow-hidden rounded-[2rem] border border-outline-variant/30 bg-chrome-dark text-white shadow-[0_24px_60px_rgba(15,23,42,0.16)]">
            <div className="px-6 py-8 md:px-10">
              <p className="text-xs font-semibold uppercase tracking-[0.28em] text-primary-fixed-dim">
                Integrated E-Commerce
              </p>
              <div className="mt-4 flex flex-col gap-6 md:flex-row md:items-end md:justify-between">
                <div className="max-w-2xl">
                  <h1 className="text-4xl font-headline font-extrabold md:text-5xl">
                    Launch the online counter without leaving ArggonStores.
                  </h1>
                  <p className="mt-3 text-sm text-slate-300 md:text-base">
                    This storefront reads from your live product catalog and creates pending-payment orders
                    directly in the platform.
                  </p>
                </div>
                <div className="rounded-3xl border border-white/10 bg-white/5 px-4 py-3 text-sm text-slate-200 backdrop-blur">
                  Próximamente Mercado Pago:
                  <span className="block pt-1 text-xs text-slate-400">
                    preferencia de checkout + confirmación por webhook
                  </span>
                </div>
              </div>
            </div>
          </div>

          <div className="mt-6">
            <div className="relative">
              <span className="material-symbols-outlined absolute left-4 top-1/2 -translate-y-1/2 text-on-surface-variant">
                search
              </span>
              <input
                type="text"
                value={search}
                onChange={(event) => setSearch(event.target.value)}
                placeholder="Buscar por producto o código..."
                className="w-full rounded-full border border-outline-variant/40 bg-surface-container-lowest py-3 pl-12 pr-4 text-sm shadow-sm outline-none transition focus:border-primary/50 focus:ring-2 focus:ring-primary/10"
              />
            </div>
          </div>

          {isLoading && <p className="mt-6 text-sm text-on-surface-variant">Cargando catálogo...</p>}
          {isError && <p className="mt-6 text-sm text-error">No se pudo cargar el catálogo.</p>}

          <div className="mt-6 grid gap-4 md:grid-cols-2 xl:grid-cols-3">
            {data?.items.map((product) => (
              <article
                key={product.id}
                className="group rounded-[1.75rem] border border-outline-variant/30 bg-surface-container-lowest p-5 shadow-[0_18px_40px_rgba(15,23,42,0.06)] transition-transform hover:-translate-y-1"
              >
                <div className="flex items-start justify-between gap-4">
                  <div>
                    <p className="text-xs uppercase tracking-[0.2em] text-on-surface-variant">
                      {product.categoryName ?? 'Catálogo'}
                    </p>
                    <h2 className="mt-2 text-xl font-headline font-bold">{product.name}</h2>
                  </div>
                  <div className="rounded-full bg-primary/10 px-3 py-1 text-xs font-semibold text-primary">
                    {product.unitType}
                  </div>
                </div>

                <p className="mt-3 min-h-[3.75rem] text-sm text-on-surface-variant">
                  {product.description || 'Disponible desde tu inventario en vivo.'}
                </p>

                <div className="mt-5 flex items-end justify-between">
                  <div>
                    <p className="text-xs uppercase tracking-[0.2em] text-on-surface-variant">Precio</p>
                    <p className="mt-1 text-2xl font-headline font-bold">{formatMoney(product.price)}</p>
                  </div>
                  <div className="text-right text-xs text-on-surface-variant">
                    <p>{product.availableStock} disponible</p>
                    <p>{product.barcode}</p>
                  </div>
                </div>

                <button
                  type="button"
                  onClick={() => addToCart(product)}
                  className="mt-5 inline-flex w-full items-center justify-center rounded-full bg-primary px-4 py-3 text-sm font-semibold text-on-primary transition-colors hover:bg-primary/90"
                >
                  Agregar al carrito
                </button>
              </article>
            ))}
          </div>
        </section>

        <aside className="w-full lg:sticky lg:top-6 lg:w-[25rem] lg:self-start">
          <div className="rounded-[2rem] border border-outline-variant/30 bg-surface-container-lowest p-6 shadow-[0_24px_60px_rgba(15,23,42,0.08)]">
            <div className="flex items-center justify-between">
              <div>
                <p className="text-xs font-semibold uppercase tracking-[0.24em] text-on-surface-variant">
                  Carrito
                </p>
                <h2 className="mt-2 text-2xl font-headline font-bold">Finalizar</h2>
              </div>
              <div className="rounded-full bg-secondary/10 px-3 py-1 text-xs font-semibold text-secondary">
                {cartItems.length} artículos
              </div>
            </div>

            <div className="mt-5 space-y-3">
              {cartItems.length === 0 && (
                <p className="rounded-2xl bg-surface px-4 py-5 text-sm text-on-surface-variant">
                  Tu carrito está vacío. Agrega productos del catálogo para comenzar un pedido.
                </p>
              )}

              {cartItems.map((item) => {
                const step = getStepForProduct(item.product);

                return (
                  <div key={item.product.id} className="rounded-2xl bg-surface px-4 py-4">
                    <div className="flex items-start justify-between gap-3">
                      <div>
                        <p className="font-semibold">{item.product.name}</p>
                        <p className="text-xs text-on-surface-variant">{formatMoney(item.product.price)} cada uno</p>
                      </div>
                      <button
                        type="button"
                        onClick={() => removeFromCart(item.product.id)}
                        className="rounded-full p-1 text-on-surface-variant transition-colors hover:bg-error/10 hover:text-error"
                      >
                        <span className="material-symbols-outlined text-[18px]">close</span>
                      </button>
                    </div>

                    <div className="mt-3 flex items-center justify-between gap-3">
                      <div className="flex items-center gap-2">
                        <button
                          type="button"
                          onClick={() => updateQuantity(item.product.id, Math.max(0, item.quantity - step))}
                          className="rounded-full border border-outline-variant/40 px-3 py-1 text-sm"
                        >
                          -
                        </button>
                        <input
                          type="number"
                          min={step}
                          step={step}
                          value={item.quantity}
                          onChange={(event) => updateQuantity(item.product.id, Number(event.target.value))}
                          className="w-20 rounded-full border border-outline-variant/40 bg-surface-container-low px-3 py-1 text-center text-sm outline-none"
                        />
                        <button
                          type="button"
                          onClick={() => updateQuantity(item.product.id, item.quantity + step)}
                          className="rounded-full border border-outline-variant/40 px-3 py-1 text-sm"
                        >
                          +
                        </button>
                      </div>

                      <p className="text-sm font-semibold">
                        {formatMoney(item.product.price * item.quantity * (1 + item.product.taxRate))}
                      </p>
                    </div>
                  </div>
                );
              })}
            </div>

            <div className="mt-6 space-y-3 border-t border-outline-variant/30 pt-5">
              <div className="grid gap-3 sm:grid-cols-2">
                <input
                  type="text"
                  value={checkoutState.customerName}
                  onChange={(event) => handleCheckoutFieldChange('customerName', event.target.value)}
                  placeholder="Nombre del cliente"
                  className="rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
                />
                <input
                  type="email"
                  value={checkoutState.customerEmail}
                  onChange={(event) => handleCheckoutFieldChange('customerEmail', event.target.value)}
                  placeholder="Email del cliente"
                  className="rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
                />
              </div>

              <div className="grid gap-3 sm:grid-cols-2">
                <input
                  type="text"
                  value={checkoutState.customerPhone}
                  onChange={(event) => handleCheckoutFieldChange('customerPhone', event.target.value)}
                  placeholder="Teléfono del cliente"
                  className="rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
                />
                <select
                  value={checkoutState.fulfillmentMethod}
                  onChange={(event) =>
                    handleCheckoutFieldChange('fulfillmentMethod', event.target.value as FulfillmentMethod)
                  }
                  className="rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
                >
                  <option value="Delivery">Entrega</option>
                  <option value="Pickup">Retiro</option>
                </select>
              </div>

              {checkoutState.fulfillmentMethod === 'Delivery' && (
                <>
                  <input
                    type="text"
                    value={checkoutState.shippingAddressLine1}
                    onChange={(event) => handleCheckoutFieldChange('shippingAddressLine1', event.target.value)}
                    placeholder="Dirección línea 1"
                    className="w-full rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
                  />
                  <input
                    type="text"
                    value={checkoutState.shippingAddressLine2}
                    onChange={(event) => handleCheckoutFieldChange('shippingAddressLine2', event.target.value)}
                    placeholder="Dirección línea 2"
                    className="w-full rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
                  />
                  <div className="grid gap-3 sm:grid-cols-3">
                    <input
                      type="text"
                      value={checkoutState.city}
                      onChange={(event) => handleCheckoutFieldChange('city', event.target.value)}
                      placeholder="Ciudad"
                      className="rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
                    />
                    <input
                      type="text"
                      value={checkoutState.stateOrProvince}
                      onChange={(event) => handleCheckoutFieldChange('stateOrProvince', event.target.value)}
                      placeholder="Provincia"
                      className="rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
                    />
                    <input
                      type="text"
                      value={checkoutState.postalCode}
                      onChange={(event) => handleCheckoutFieldChange('postalCode', event.target.value)}
                      placeholder="Código postal"
                      className="rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
                    />
                  </div>
                </>
              )}

              <textarea
                value={checkoutState.notes}
                onChange={(event) => handleCheckoutFieldChange('notes', event.target.value)}
                placeholder="Notas del pedido"
                rows={3}
                className="w-full rounded-2xl border border-outline-variant/40 bg-surface px-4 py-3 text-sm outline-none focus:border-primary/50"
              />
            </div>

            <div className="mt-6 rounded-3xl bg-surface px-4 py-5">
              <div className="flex items-center justify-between text-sm">
                <span className="text-on-surface-variant">Subtotal</span>
                <span>{formatMoney(totals.subTotal)}</span>
              </div>
              <div className="mt-2 flex items-center justify-between text-sm">
                <span className="text-on-surface-variant">Impuesto estimado</span>
                <span>{formatMoney(totals.taxTotal)}</span>
              </div>
              <div className="mt-4 flex items-center justify-between border-t border-outline-variant/30 pt-4">
                <span className="text-sm font-semibold uppercase tracking-[0.2em] text-on-surface-variant">Total</span>
                <span className="text-2xl font-headline font-bold">{formatMoney(totals.total)}</span>
              </div>
            </div>

            {checkoutError && (
              <p className="mt-4 rounded-2xl bg-error/10 px-4 py-3 text-sm text-error">{checkoutError}</p>
            )}

            <button
              type="button"
              onClick={() => void handleSubmitOrder()}
              disabled={upsertCart.isPending || createOrder.isPending || cartItems.length === 0}
              className="mt-5 inline-flex w-full items-center justify-center rounded-full bg-primary px-4 py-3 text-sm font-semibold text-on-primary transition-colors hover:bg-primary/90 disabled:cursor-not-allowed disabled:opacity-60"
            >
              {upsertCart.isPending || createOrder.isPending ? 'Creando pedido...' : 'Crear pedido en espera de pago'}
            </button>
          </div>
        </aside>
      </div>
    </div>
  );
}
