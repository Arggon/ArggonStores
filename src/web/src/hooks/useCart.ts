import { useEffect, useMemo, useState } from 'react';

import type { CartItem } from '../types/cart';
import type { ProductDto } from '../types/product';
import { getProductPrice } from '../types/product';
import { calculateLineTotal, roundMoney } from '../utils/money';

const STORAGE_KEY = 'pos_cart';

function readStoredCart(): CartItem[] {
  try {
    const storedCart = localStorage.getItem(STORAGE_KEY);
    if (!storedCart) {
      return [];
    }

    const parsedCart = JSON.parse(storedCart);
    return Array.isArray(parsedCart) ? parsedCart : [];
  } catch {
    return [];
  }
}

function createCartItem(product: ProductDto, weight?: number, quantity = 1): CartItem {
  const unitPrice = getProductPrice(product);
  const measuredQuantity = product.unitType === 'Weight' ? weight ?? 0 : quantity;

  return {
    productId: product.id,
    productName: product.name,
    barcode: product.barcode,
    unitType: product.unitType,
    unitPrice,
    taxRate: product.taxRate,
    quantity,
    weight: product.unitType === 'Weight' ? weight : undefined,
    lineTotal: calculateLineTotal(unitPrice, measuredQuantity),
  };
}

export function useCart() {
  const [items, setItems] = useState<CartItem[]>(readStoredCart);

  useEffect(() => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(items));
  }, [items]);

  const addItem = (product: ProductDto, weight?: number, quantity = 1) => {
    setItems((currentItems) => {
      if (product.unitType === 'Unit') {
        const existingIndex = currentItems.findIndex((item) => item.productId === product.id && item.unitType === 'Unit');

        if (existingIndex >= 0) {
          return currentItems.map((item, index) => {
            if (index !== existingIndex) {
              return item;
            }

            const newQuantity = item.quantity + quantity;

            return {
              ...item,
              quantity: newQuantity,
              lineTotal: calculateLineTotal(item.unitPrice, newQuantity),
            };
          });
        }
      }

      return [...currentItems, createCartItem(product, weight, quantity)];
    });
  };

  const removeItem = (index: number) => {
    setItems((currentItems) => currentItems.filter((_, itemIndex) => itemIndex !== index));
  };

  const updateQuantity = (index: number, qty: number) => {
    setItems((currentItems) => {
      if (qty <= 0) {
        return currentItems.filter((_, itemIndex) => itemIndex !== index);
      }

      return currentItems.map((item, itemIndex) => {
        if (itemIndex !== index) {
          return item;
        }

        if (item.unitType === 'Weight') {
          const weight = qty;
          return {
            ...item,
            quantity: 1,
            weight,
            lineTotal: calculateLineTotal(item.unitPrice, weight),
          };
        }

        return {
          ...item,
          quantity: qty,
          lineTotal: calculateLineTotal(item.unitPrice, qty),
        };
      });
    });
  };

  const clearCart = () => {
    setItems([]);
  };

  const totals = useMemo(() => {
    const subTotal = roundMoney(items.reduce((sum, item) => sum + item.lineTotal, 0));
    const taxTotal = roundMoney(items.reduce((sum, item) => sum + calculateLineTotal(item.lineTotal, item.taxRate), 0));
    const total = roundMoney(subTotal + taxTotal);

    return { subTotal, taxTotal, total };
  }, [items]);

  return {
    items,
    addItem,
    removeItem,
    updateQuantity,
    clearCart,
    getSubTotal: () => totals.subTotal,
    getTaxTotal: () => totals.taxTotal,
    getTotal: () => totals.total,
  };
}

export type UseCartResult = ReturnType<typeof useCart>;
