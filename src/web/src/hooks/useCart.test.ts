import { act, renderHook } from '@testing-library/react';
import type { ProductDto } from '../types/product';
import { useCart } from './useCart';

function createProduct(overrides: Partial<ProductDto> = {}): ProductDto {
  return {
    id: 1,
    name: 'Whole Milk 1L',
    barcode: '10001',
    unitPrice: 3.99,
    unitType: 'Unit',
    taxRate: 0.07,
    stock: 100,
    isActive: true,
    category: {
      id: 10,
      name: 'Dairy',
    },
    ...overrides,
  };
}

describe('useCart', () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it('restores persisted cart items from localStorage on mount', () => {
    localStorage.setItem('pos_cart', JSON.stringify([
      {
        productId: 7,
        productName: 'Bananas',
        barcode: '20002',
        unitType: 'Weight',
        unitPrice: 1.29,
        taxRate: 0.05,
        quantity: 1,
        weight: 1.5,
        lineTotal: 1.94,
      },
    ]));

    const { result } = renderHook(() => useCart());

    expect(result.current.items).toEqual([
      expect.objectContaining({
        productId: 7,
        productName: 'Bananas',
        unitType: 'Weight',
        weight: 1.5,
        lineTotal: 1.94,
      }),
    ]);
  });

  it('increments duplicate unit items, snapshots price, and persists changes', () => {
    const { result } = renderHook(() => useCart());

    const milk = createProduct();

    act(() => {
      result.current.addItem(milk);
    });

    const changedPriceMilk = createProduct({ unitPrice: 4.99 });

    act(() => {
      result.current.addItem(changedPriceMilk);
    });

    expect(result.current.items).toHaveLength(1);
    expect(result.current.items[0]).toEqual(
      expect.objectContaining({
        productId: 1,
        productName: 'Whole Milk 1L',
        unitType: 'Unit',
        unitPrice: 3.99,
        quantity: 2,
        lineTotal: 7.98,
      }),
    );

    expect(JSON.parse(localStorage.getItem('pos_cart') ?? '[]')).toEqual(result.current.items);
  });

  it('always adds separate weighable lines and calculates totals with rounded tax', () => {
    const { result } = renderHook(() => useCart());

    const bananas = createProduct({
      id: 2,
      name: 'Bananas',
      barcode: '20002',
      unitType: 'Weight',
      unitPrice: 1.29,
      taxRate: 0.05,
      category: {
        id: 11,
        name: 'Produce',
      },
    });

    act(() => {
      result.current.addItem(bananas, 1.5);
      result.current.addItem(bananas, 0.75);
    });

    expect(result.current.items).toHaveLength(2);
    expect(result.current.items[0]).toEqual(expect.objectContaining({ weight: 1.5, quantity: 1, lineTotal: 1.94 }));
    expect(result.current.items[1]).toEqual(expect.objectContaining({ weight: 0.75, quantity: 1, lineTotal: 0.97 }));
    expect(result.current.getSubTotal()).toBe(2.91);
    expect(result.current.getTaxTotal()).toBe(0.15);
    expect(result.current.getTotal()).toBe(3.06);
  });

  it('updates quantities, removes invalid quantities, and clears cart', () => {
    const { result } = renderHook(() => useCart());

    const milk = createProduct();
    const bread = createProduct({
      id: 3,
      name: 'Bread',
      barcode: '30003',
      unitPrice: 2.49,
      taxRate: 0,
      category: {
        id: 12,
        name: 'Bakery',
      },
    });

    act(() => {
      result.current.addItem(milk);
      result.current.addItem(bread);
    });

    act(() => {
      result.current.updateQuantity(0, 3);
    });

    expect(result.current.items[0]).toEqual(expect.objectContaining({ quantity: 3, lineTotal: 11.97 }));

    act(() => {
      result.current.updateQuantity(1, 0);
    });

    expect(result.current.items).toHaveLength(1);

    act(() => {
      result.current.clearCart();
    });

    expect(result.current.items).toEqual([]);
    expect(localStorage.getItem('pos_cart')).toBe('[]');
  });
});
