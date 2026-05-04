export type UnitType = 'Unit' | 'Weight';

export interface CategoryDto {
  id: number;
  name: string;
}

export interface ProductDto {
  id: number | string;
  name: string;
  barcode: string | null;
  unitPrice?: number;
  price?: number;
  basePrice?: number;
  unitType: UnitType;
  taxRate: number;
  stock: number;
  isActive: boolean;
  category: CategoryDto | { name: string; parentName?: string | null };
}

export function getProductPrice(product: ProductDto): number {
  return product.unitPrice ?? product.price ?? 0;
}

export interface PaginatedResponse<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}
