import { useState, useEffect } from 'react';
import { useQuery } from '@tanstack/react-query';
import { apiClient } from '../services/api';
import type { ProductDto, PaginatedResponse } from '../types/product';

export function useProductSearch(searchTerm: string) {
  const [debouncedTerm, setDebouncedTerm] = useState(searchTerm);

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedTerm(searchTerm), 300);
    return () => clearTimeout(timer);
  }, [searchTerm]);

  const { data, isLoading } = useQuery({
    queryKey: ['products', 'search', debouncedTerm],
    queryFn: () => apiClient.get<PaginatedResponse<ProductDto>>('/products?search=' + encodeURIComponent(debouncedTerm)),
    enabled: debouncedTerm.trim().length > 0,
  });

  return {
    products: data?.items || [],
    isLoading,
  };
}

