import { initMercadoPago, Payment } from '@mercadopago/sdk-react';
import { useEffect, useState } from 'react';

interface MercadoPagoPaymentBrickProps {
  preferenceId: string;
  publicKey: string;
  orderTotal: number;
  orderId: string;
  onPaymentSubmit?: (data: { selectedPaymentMethod: string; formData: unknown }) => void;
  onPaymentError?: (error: Error) => void;
}

export function MercadoPagoPaymentBrick({
  preferenceId,
  publicKey,
  orderTotal,
  orderId,
  onPaymentSubmit,
  onPaymentError,
}: MercadoPagoPaymentBrickProps) {
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  useEffect(() => {
    let mounted = true;

    async function init() {
      try {
        initMercadoPago(publicKey);
        if (mounted) setIsLoading(false);
      } catch (err) {
        if (mounted) {
          const message = err instanceof Error ? err.message : 'Error initializing MercadoPago';
          setError(message);
          setIsLoading(false);
          onPaymentError?.(new Error(message));
        }
      }
    }

    init();
    return () => { mounted = false; };
  }, [publicKey, onPaymentError]);

  const onReady = () => setIsLoading(false);

  const handleSubmit = async (param: { selectedPaymentMethod: string; formData: unknown }) => {
    setIsSubmitting(true);
    console.log('[MercadoPagoPaymentBrick] Submit started for order:', orderId, param.selectedPaymentMethod);
    onPaymentSubmit?.(param);
    console.log('[MercadoPagoPaymentBrick] Submit callback returned');
    setIsSubmitting(false);
  };

  const handleError = (err: { message: string }) => {
    const errorObj = new Error(err.message || 'Error en el pago');
    onPaymentError?.(errorObj);
    setError(errorObj.message);
  };

  if (error) {
    return (
      <div className="rounded-2xl bg-error/10 p-4 text-center text-error">
        <p className="font-semibold">Error al cargar pago</p>
        <p className="text-sm mt-1">{error}</p>
      </div>
    );
  }

  if (isLoading) {
    return (
      <div className="rounded-2xl bg-surface-container-low p-8 text-center">
        <div className="animate-spin rounded-full h-8 w-8 border-2 border-primary border-t-transparent mx-auto" />
        <p className="text-sm text-on-surface-variant mt-3">Cargando opciones de pago...</p>
      </div>
    );
  }

  return (
    <div id="pos-mercadopago-brick" className="bg-surface-container-low rounded-2xl p-4">
      {isSubmitting && (
        <div className="mb-3 flex items-center justify-center gap-2 rounded-xl bg-primary/10 px-4 py-2 text-sm text-primary">
          <div className="h-4 w-4 animate-spin rounded-full border-2 border-primary border-t-transparent" />
          Procesando pago...
        </div>
      )}
      <Payment
        initialization={{
          amount: orderTotal,
          preferenceId,
        }}
        customization={{
          paymentMethods: {
            creditCard: 'all',
            debitCard: 'all',
          },
        }}
        onReady={onReady}
        onError={handleError}
        onSubmit={handleSubmit}
      />
    </div>
  );
}
