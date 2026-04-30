import { render, screen, fireEvent } from '@testing-library/react';
import { describe, it, expect, vi } from 'vitest';
import { Receipt } from './Receipt';
import type { CreateSaleResponse } from '../types/sale';

const mockSale: CreateSaleResponse = {
  id: 'some-id',
  externalId: 'ext-id',
  receiptNumber: 'T001-20260407-0001',
  items: [
    {
      id: 'item-1',
      productId: 'p-1',
      barcode: '123',
      productName: 'Whole Milk',
      quantity: 2,
      unitPrice: 3.99,
      lineTotal: 7.98,
      taxRate: 0.08,
    },
    {
      id: 'item-2',
      productId: 'p-2',
      barcode: '456',
      productName: 'Bananas',
      quantity: 1.5,
      unitPrice: 1.29,
      lineTotal: 1.94,
      taxRate: 0.08,
    },
    {
      id: 'item-3',
      productId: 'p-3',
      barcode: '789',
      productName: 'Cheddar Cheese',
      quantity: 1,
      unitPrice: 5.49,
      lineTotal: 5.49,
      taxRate: 0.08,
    },
  ],
  subTotal: 15.41,
  taxTotal: 1.23,
  total: 16.64,
  cashTendered: 20.00,
  changeGiven: 3.36,
  cashierName: 'John Doe',
  createdAt: '2026-04-07T14:35:00Z',
};

describe('Receipt Component', () => {
  it('renders receipt details correctly', () => {
    const onNewSale = vi.fn();
    render(<Receipt sale={mockSale} onNewSale={onNewSale} />);

    // Header
    expect(screen.getByText('ARGGON STORES')).toBeInTheDocument();
    expect(screen.getByText('123 Main St, City')).toBeInTheDocument();
    
    // Details
    expect(screen.getByText(/Recibo: T001-20260407-0001/i)).toBeInTheDocument();
    expect(screen.getByText(/Cajero: John Doe/i)).toBeInTheDocument();

    // Items
    expect(screen.getByText('Whole Milk')).toBeInTheDocument();
    expect(screen.getByText('Bananas 1.5kg')).toBeInTheDocument();
    expect(screen.getByText('@ $1.29/kg')).toBeInTheDocument();
    expect(screen.getByText('Cheddar Cheese')).toBeInTheDocument();

    // Totals
    expect(screen.getByText('Subtotal:')).toBeInTheDocument();
    expect(screen.getByText('$15.41')).toBeInTheDocument();
    expect(screen.getByText('Impuesto:')).toBeInTheDocument();
    expect(screen.getByText('$1.23')).toBeInTheDocument();
    expect(screen.getByText('TOTAL:')).toBeInTheDocument();
    expect(screen.getByText('$16.64')).toBeInTheDocument();
    expect(screen.getByText('Efectivo:')).toBeInTheDocument();
    expect(screen.getByText('$20.00')).toBeInTheDocument();
    expect(screen.getByText('Cambio:')).toBeInTheDocument();
    expect(screen.getByText('$3.36')).toBeInTheDocument();

    // Footer
    expect(screen.getByText('¡Gracias por tu compra!')).toBeInTheDocument();
  });

  it('calls onNewSale when New Sale button is clicked', () => {
    const onNewSale = vi.fn();
    render(<Receipt sale={mockSale} onNewSale={onNewSale} />);

    fireEvent.click(screen.getByRole('button', { name: /nueva venta/i }));
    expect(onNewSale).toHaveBeenCalledTimes(1);
  });

  it('calls window.print when Print Receipt button is clicked', () => {
    const onNewSale = vi.fn();
    const printSpy = vi.spyOn(window, 'print').mockImplementation(() => {});
    
    render(<Receipt sale={mockSale} onNewSale={onNewSale} />);

    fireEvent.click(screen.getByRole('button', { name: /imprimir recibo/i }));
    expect(printSpy).toHaveBeenCalledTimes(1);
    
    printSpy.mockRestore();
  });
});
