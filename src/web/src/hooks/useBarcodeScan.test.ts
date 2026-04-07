import { renderHook, waitFor } from '@testing-library/react';
import { useBarcodeScan } from './useBarcodeScan';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { apiClient } from '../services/api';

vi.mock('../services/api', () => ({
  apiClient: { get: vi.fn() },
}));

describe('useBarcodeScan', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('triggers onProductFound on valid scan', async () => {
    const onFound = vi.fn();
    const onNotFound = vi.fn();
    vi.mocked(apiClient.get).mockResolvedValueOnce({ id: 1, name: 'Milk' });

    renderHook(() => useBarcodeScan(onFound, onNotFound));

    const chars = '123456'.split('');
    chars.forEach(char => {
      document.dispatchEvent(new KeyboardEvent('keydown', { key: char }));
      vi.setSystemTime(vi.getMockedSystemTime() ?? Date.now() + 10);
    });

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));

    await waitFor(() => {
      expect(apiClient.get).toHaveBeenCalledWith('/products/barcode/123456');
      expect(onFound).toHaveBeenCalledWith({ id: 1, name: 'Milk' });
      expect(onNotFound).not.toHaveBeenCalled();
    });
  });

  it('triggers onNotFound on 404', async () => {
    const onFound = vi.fn();
    const onNotFound = vi.fn();
    vi.mocked(apiClient.get).mockRejectedValueOnce(new Error('Not found'));

    renderHook(() => useBarcodeScan(onFound, onNotFound));

    const chars = '9876'.split('');
    chars.forEach(char => {
      document.dispatchEvent(new KeyboardEvent('keydown', { key: char }));
    });
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));

    await waitFor(() => {
      expect(apiClient.get).toHaveBeenCalledWith('/products/barcode/9876');
      expect(onNotFound).toHaveBeenCalled();
    });
  });
});
