import React from 'react';
import type { CreateSaleResponse } from '../types/sale';
import { formatMoney } from '../utils/money';
import { Button } from './ui/Button';

// Must import print styles in index.css or here
import '../print.css';

interface ReceiptProps {
  sale: CreateSaleResponse;
  onNewSale: () => void;
}

export const Receipt: React.FC<ReceiptProps> = ({ sale, onNewSale }) => {
  const handlePrint = () => {
    window.print();
  };

  const formatDate = (dateString: string) => {
    const d = new Date(dateString);
    const yyyy = d.getFullYear();
    const mm = String(d.getMonth() + 1).padStart(2, '0');
    const dd = String(d.getDate()).padStart(2, '0');
    const hh = String(d.getHours()).padStart(2, '0');
    const min = String(d.getMinutes()).padStart(2, '0');
    return `${yyyy}-${mm}-${dd} ${hh}:${min}`;
  };

  return (
    <div className="fixed inset-0 z-50 bg-gray-100 flex flex-col items-center justify-center p-4">
      
      {/* Receipt Container */}
      <div 
        id="receipt-content" 
        className="bg-white p-6 shadow-xl rounded-md w-full max-w-[350px] font-mono text-sm leading-tight text-gray-900 overflow-y-auto max-h-[70vh] flex flex-col items-stretch"
      >
        <div className="text-center mb-4">
          <div>=============================</div>
          <div className="font-bold text-lg">ARGGON STORES</div>
          <div>123 Main St, City</div>
          <div>=============================</div>
        </div>

        <div className="mb-4">
          <div>Date: {formatDate(sale.createdAt)}</div>
          <div>Receipt: {sale.receiptNumber}</div>
          <div>Cashier: {sale.cashierName}</div>
          <div>-----------------------------</div>
        </div>

        <div className="mb-4 flex-grow">
          {sale.items.map((item, index) => {
            const isWeight = item.quantity % 1 !== 0;
            return (
              <div key={index} className="mb-2">
                <div className="flex justify-between">
                  <span>
                    {item.productName}
                    {isWeight ? ` ${item.quantity}kg` : ''}
                  </span>
                  {!isWeight && <span>x{item.quantity}</span>}
                  <span>{formatMoney(item.lineTotal)}</span>
                </div>
                {isWeight && (
                  <div className="pl-4 text-xs text-gray-600">
                    @ {formatMoney(item.unitPrice)}/kg
                  </div>
                )}
              </div>
            );
          })}
        </div>

        <div className="mb-4">
          <div>-----------------------------</div>
          <div className="flex justify-between">
            <span>Subtotal:</span>
            <span>{formatMoney(sale.subTotal)}</span>
          </div>
          <div className="flex justify-between">
            <span>Tax (8%):</span>
            <span>{formatMoney(sale.taxTotal)}</span>
          </div>
          <div className="flex justify-between font-bold text-base mt-1">
            <span>TOTAL:</span>
            <span>{formatMoney(sale.total)}</span>
          </div>
          <div className="flex justify-between mt-2">
            <span>Cash:</span>
            <span>{formatMoney(sale.cashTendered)}</span>
          </div>
          <div className="flex justify-between">
            <span>Change:</span>
            <span>{formatMoney(sale.changeGiven)}</span>
          </div>
        </div>

        <div className="text-center mt-2">
          <div>=============================</div>
          <div className="font-bold">Thank you for shopping!</div>
          <div>=============================</div>
        </div>
      </div>

      {/* Action Buttons (Hidden on print via print.css) */}
      <div className="no-print mt-6 flex gap-4 w-full max-w-[350px]">
        <Button 
          variant="secondary" 
          onClick={handlePrint}
          className="flex-1"
        >
          Print Receipt
        </Button>
        <Button 
          variant="primary" 
          onClick={onNewSale}
          className="flex-1"
        >
          New Sale
        </Button>
      </div>
    </div>
  );
};
