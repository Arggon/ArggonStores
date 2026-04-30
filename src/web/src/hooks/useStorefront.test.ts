import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { renderHook, waitFor } from '@testing-library/react';
import React from 'react';

vi.mock('../services/api', () => ({
  publicApiClient: {
    get: vi.fn(),
    post: vi.fn(),
  },
}));

import { publicApiClient } from '../services/api';
import {
  useCreateStorefrontOrder,
  useCreateStorefrontOrderPaymentPreference,
  useGetStorefrontOrder,
  useStorefrontProducts,
  useUpsertStorefrontCart,
} from './useStorefront';

function createWrapper() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return ({ children }: { children: React.ReactNode }) =>
    React.createElement(QueryClientProvider, { client: queryClient }, children);
}

const mockApiGet = vi.mocked(publicApiClient.get);
const mockApiPost = vi.mocked(publicApiClient.post);

describe('useStorefront', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('calls storefront products endpoint with query params', async () => {
    mockApiGet.mockResolvedValue({ items: [], totalCount: 0, totalPages: 1, page: 2, pageSize: 20 });

    const wrapper = createWrapper();
    const { result } = renderHook(() => useStorefrontProducts({ search: 'milk', page: 2, pageSize: 20, categoryId: 'cat-1' }, 'demo'), { wrapper });

    await waitFor(() => {
      expect(result.current.data).toBeDefined();
    });

    expect(mockApiGet).toHaveBeenCalledWith(
      '/storefront/products?subdomain=demo&search=milk&page=2&pageSize=20&categoryId=cat-1',
    );
  });

  it('calls storefront products endpoint without query string when params are empty', async () => {
    mockApiGet.mockResolvedValue({ items: [], totalCount: 0, totalPages: 1, page: 1, pageSize: 20 });

    const wrapper = createWrapper();
    renderHook(() => useStorefrontProducts(), { wrapper });

    await waitFor(() => {
      expect(mockApiGet).toHaveBeenCalledWith('/storefront/products');
    });
  });

  it('posts to storefront carts with subdomain when upserting cart', async () => {
    mockApiPost.mockResolvedValue({ id: 'cart-1', items: [], total: 0 });

    const wrapper = createWrapper();
    const { result } = renderHook(() => useUpsertStorefrontCart('demo'), { wrapper });

    await result.current.mutateAsync({ items: [{ productId: 'p1', quantity: 2 }] });

    expect(mockApiPost).toHaveBeenCalledWith(
      '/storefront/carts?subdomain=demo',
      { items: [{ productId: 'p1', quantity: 2 }] },
    );
  });

  it('does not include subdomain when upserting cart without one', async () => {
    mockApiPost.mockResolvedValue({ id: 'cart-1', items: [], total: 0 });

    const wrapper = createWrapper();
    const { result } = renderHook(() => useUpsertStorefrontCart(), { wrapper });

    await result.current.mutateAsync({ items: [{ productId: 'p1', quantity: 2 }] });

    expect(mockApiPost).toHaveBeenCalledWith(
      '/storefront/carts',
      { items: [{ productId: 'p1', quantity: 2 }] },
    );
  });

  it('posts to storefront orders when creating an order', async () => {
    mockApiPost.mockResolvedValue({ id: 'order-1' });

    const wrapper = createWrapper();
    const { result } = renderHook(() => useCreateStorefrontOrder(), { wrapper });

    await result.current.mutateAsync({
      cartId: 'cart-123',
      customerName: 'John Doe',
      customerEmail: 'john@example.com',
      fulfillmentMethod: 'Pickup',
    });

    expect(mockApiPost).toHaveBeenCalledWith('/storefront/orders', {
      cartId: 'cart-123',
      customerName: 'John Doe',
      customerEmail: 'john@example.com',
      fulfillmentMethod: 'Pickup',
    });
  });

  it('fetches storefront orders by id when enabled', async () => {
    mockApiGet.mockResolvedValue({ id: 'order-1' });

    const wrapper = createWrapper();
    const { result } = renderHook(() => useGetStorefrontOrder('order-1'), { wrapper });

    await waitFor(() => {
      expect(result.current.data).toBeDefined();
    });

    expect(mockApiGet).toHaveBeenCalledWith('/storefront/orders/order-1');
  });

  it('does not fetch storefront order when disabled', () => {
    const wrapper = createWrapper();

    renderHook(() => useGetStorefrontOrder('order-1', false), { wrapper });

    expect(mockApiGet).not.toHaveBeenCalled();
  });

  it('posts payment preference using order id and token', async () => {
    mockApiPost.mockResolvedValue({ init_point: 'https://pay.example', preference_id: 'pref-1' });

    const wrapper = createWrapper();
    const { result } = renderHook(() => useCreateStorefrontOrderPaymentPreference(), { wrapper });

    await result.current.mutateAsync({ orderId: 'order-1', token: 'tok_123' });

    expect(mockApiPost).toHaveBeenCalledWith(
      '/storefront/orders/order-1/payment-preference?token=tok_123',
      {},
    );
  });

  it('posts payment preference without token when token is omitted', async () => {
    mockApiPost.mockResolvedValue({ init_point: 'https://pay.example', preference_id: 'pref-1' });

    const wrapper = createWrapper();
    const { result } = renderHook(() => useCreateStorefrontOrderPaymentPreference(), { wrapper });

    await result.current.mutateAsync({ orderId: 'order-1' });

    expect(mockApiPost).toHaveBeenCalledWith('/storefront/orders/order-1/payment-preference', {});
  });

  it('does not fetch storefront order when order id is empty', () => {
    const wrapper = createWrapper();

    const { result } = renderHook(() => useGetStorefrontOrder('', true), { wrapper });

    expect(mockApiGet).not.toHaveBeenCalled();
    expect(result.current.isFetching).toBe(false);
    expect(result.current.fetchStatus).toBe('idle');
  });
});
