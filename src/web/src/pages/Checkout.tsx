import { useState } from "react";

import { Cart } from "../components/Cart";
import { CartItemsGrid } from "../components/CartItemsGrid";
import { CashPaymentModal } from "../components/CashPaymentModal";
import { CheckoutPanel } from "../components/CheckoutPanel";
import { NumericKeypad } from "../components/ui/NumericKeypad";
import { ProductSearch } from "../components/ProductSearch";
import { Receipt } from "../components/Receipt";
import { Toast } from "../components/ui/Toast";
import { UnitProductModal } from "../components/UnitProductModal";
import { WeightEntryModal } from "../components/WeightEntryModal";
import { useCart } from "../hooks/useCart";
import { useSale } from "../hooks/useSale";
import type { ProductDto } from "../types/product";
import type { CreateSaleRequest, CreateSaleResponse } from "../types/sale";

export function Checkout() {
    const cart = useCart();
    const { createSale } = useSale();
    const [weightedProduct, setWeightedProduct] = useState<ProductDto | null>(
        null,
    );
    const [unitProduct, setUnitProduct] = useState<ProductDto | null>(null);
    const [showPayModal, setShowPayModal] = useState(false);
    const [completedSale, setCompletedSale] =
        useState<CreateSaleResponse | null>(null);
    const [statusMessage, setStatusMessage] = useState<string | null>(null);
    const [keypadValue, setKeypadValue] = useState("");

    const handleProductSelect = (product: ProductDto) => {
        setUnitProduct(product);
    };

    const handleWeightRequired = (product: ProductDto) => {
        setWeightedProduct(product);
    };

    const handleCompleteSale = async (saleRequest: CreateSaleRequest) => {
        const response = await createSale(saleRequest);
        setCompletedSale(response);
        setShowPayModal(false);
        setStatusMessage(`Venta #${response.receiptNumber} completada`);
        cart.clearCart();
    };

    if (completedSale) {
        return (
            <div id="page-checkout">
                {statusMessage && (
                    <Toast
                        message={statusMessage}
                        type="success"
                        onClose={() => setStatusMessage(null)}
                    />
                )}
                <Receipt
                    sale={completedSale}
                    onNewSale={() => {
                        setCompletedSale(null);
                        cart.clearCart();
                    }}
                />
            </div>
        );
    }

    return (
        <div id="page-checkout" className="grid h-full grid-cols-12 gap-6">
            {statusMessage && (
                <Toast
                    message={statusMessage}
                    type="success"
                    onClose={() => setStatusMessage(null)}
                />
            )}
            <section className="col-span-8 flex flex-col gap-6 overflow-hidden bg-surface rounded-3xl p-6 shadow-[0px_20px_40px_rgba(25,28,30,0.06)]">
                <ProductSearch
                    onProductSelect={handleProductSelect}
                    onWeightRequired={handleWeightRequired}
                />
                <div className="flex-1 min-h-0 overflow-y-auto">
                    <CartItemsGrid cart={cart} />
                </div>
                <div className="bg-surface-container-low rounded-3xl p-5 shadow-inner shrink-0">
                    <NumericKeypad
                        id="pos-numeric-keypad"
                        initialValue={keypadValue}
                        onChange={setKeypadValue}
                        onValue={setKeypadValue}
                        onCancel={() => setKeypadValue("")}
                    />
                </div>
            </section>

            <div className="col-span-4 flex flex-col gap-4 h-full overflow-hidden">
                <div className="flex-1 min-h-0 overflow-hidden">
                    <Cart cart={cart} />
                </div>
                <CheckoutPanel
                    cart={cart}
                    onPayClick={() => setShowPayModal(true)}
                    cashTendered={Number(keypadValue) || 0}
                />
            </div>

            <WeightEntryModal
                product={weightedProduct}
                onCancel={() => setWeightedProduct(null)}
                onConfirm={(weight) => {
                    if (weightedProduct) {
                        cart.addItem(weightedProduct, weight);
                    }
                    setWeightedProduct(null);
                }}
            />
            <UnitProductModal
                product={unitProduct}
                onCancel={() => setUnitProduct(null)}
                onConfirm={(quantity) => {
                    if (unitProduct) {
                        cart.addItem(unitProduct, undefined, quantity);
                    }
                    setUnitProduct(null);
                }}
            />
            <CashPaymentModal
                isOpen={showPayModal}
                total={cart.getTotal()}
                onComplete={handleCompleteSale}
                onCancel={() => setShowPayModal(false)}
                cart={cart}
                externalCashTendered={Number(keypadValue) || 0}
            />
        </div>
    );
}
