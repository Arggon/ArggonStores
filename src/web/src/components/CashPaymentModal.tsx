import { useCallback, useEffect, useRef, useState } from 'react';

import type { UseCartResult } from '../hooks/useCart';
import type { CreateSaleRequest } from '../types/sale';
import { formatMoney } from '../utils/money';
import { Button } from './ui/Button';
import { NumericKeypad } from './ui/NumericKeypad';
import { Toast } from './ui/Toast';

interface CashPaymentModalProps {
  isOpen: boolean;
  total: number;
  onComplete: (saleRequest: CreateSaleRequest) => Promise<void>;
  onCancel: () => void;
  cart: UseCartResult;
  externalCashTendered?: number;
}

export function CashPaymentModal({ isOpen, total, onComplete, onCancel, cart, externalCashTendered }: CashPaymentModalProps) {
  const [internalCashTendered, setInternalCashTendered] = useState(0);
  const cashTendered = externalCashTendered !== undefined ? externalCashTendered : internalCashTendered;
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const completeButtonRef = useRef<HTMLButtonElement>(null);
  const cancelButtonRef = useRef<HTMLButtonElement>(null);
  const keypadContainerRef = useRef<HTMLDivElement>(null);

  const canComplete = cashTendered >= total && !isSubmitting;

  useEffect(() => {
    if (!isOpen || isSubmitting) {
      return;
    }

    const timeoutId = window.setTimeout(() => completeButtonRef.current?.focus(), 0);

    return () => window.clearTimeout(timeoutId);
  }, [isOpen, isSubmitting]);

  const handleComplete = useCallback(async () => {
    if (!canComplete) {
      return;
    }

    try {
      setIsSubmitting(true);
      setErrorMsg(null);
      const externalId = crypto.randomUUID();
      const items = cart.items.map(i => ({
        productId: i.productId.toString(),
        quantity: i.unitType === 'Weight' ? (i.weight ?? 0) : i.quantity
      }));
      await onComplete({ externalId, cashTendered, items });
    } catch (error) {
      setErrorMsg(error instanceof Error ? error.message : 'Ocurrió un error al crear la venta');
    } finally {
      setIsSubmitting(false);
    }
  }, [canComplete, cart.items, cashTendered, onComplete]);

  useEffect(() => {
    if (!isOpen) {
      return;
    }

    const handleKeyDown = (event: KeyboardEvent) => {
      const activeElement = document.activeElement;
      const isInsideKeypad = Boolean(
        activeElement && keypadContainerRef.current?.contains(activeElement),
      );

      if (event.key === 'Escape') {
        if (isInsideKeypad) {
          return;
        }

        event.preventDefault();
        onCancel();
        return;
      }

      if (event.key !== 'Enter') {
        return;
      }

      if (
        isInsideKeypad ||
        activeElement === completeButtonRef.current ||
        activeElement === cancelButtonRef.current
      ) {
        return;
      }

      event.preventDefault();
      void handleComplete();
    };

    window.addEventListener('keydown', handleKeyDown);

    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [handleComplete, isOpen, onCancel]);

  if (!isOpen) return null;

  return (
    <div id="pos-cash-payment-modal" className="fixed inset-0 z-50 flex items-center justify-center bg-on-surface/40 backdrop-blur-sm p-4 animate-fade-in">
      <div className="w-full max-w-lg glass-modal rounded-3xl shadow-[0px_30px_60px_rgba(25,28,30,0.15)] p-8 animate-modal-in">
        {errorMsg && <Toast message={errorMsg} type="error" onClose={() => setErrorMsg(null)} />}

        {/* Header */}
        <div className="text-center mb-6">
          <p className="text-sm font-label uppercase tracking-widest text-on-surface-variant mb-1">Monto a Pagar</p>
          <p className="text-4xl font-headline font-black text-primary">{formatMoney(total)}</p>
        </div>

        {/* Cash Tendered */}
        <div className="mb-4">
          <p className="text-sm font-label uppercase tracking-widest text-on-surface-variant mb-2">Efectivo Recibido</p>
          {externalCashTendered !== undefined ? (
            <div className="bg-surface-container-low rounded-2xl p-4 text-3xl font-mono text-on-surface text-right">
              {externalCashTendered > 0 ? formatMoney(externalCashTendered) : '—'}
            </div>
          ) : (
            <div ref={keypadContainerRef}>
              <NumericKeypad
                id="pos-cash-payment-keypad"
                onValue={(v) => setInternalCashTendered(Number(v))}
                initialValue=""
                onChange={(v) => setInternalCashTendered(Number(v) || 0)}
                onCancel={onCancel}
              />
            </div>
          )}
        </div>

        {/* Actions */}
        <Button
          ref={completeButtonRef}
          variant="gradient"
          className={`w-full py-4 text-xl font-extrabold ${!canComplete && !isSubmitting ? 'opacity-50 cursor-not-allowed' : ''}`}
          aria-disabled={!canComplete}
          disabled={isSubmitting}
          onClick={() => void handleComplete()}
          data-disabled={!canComplete || undefined}
        >
          Completar Venta
        </Button>
        <Button
          ref={cancelButtonRef}
          variant="ghost"
          className="w-full mt-2 text-on-surface-variant"
          onClick={onCancel}
        >
Cancelar
        </Button>
      </div>
    </div>
  );
}
