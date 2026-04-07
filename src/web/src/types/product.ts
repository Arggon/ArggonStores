export type UnitType = 'Unit' | 'Weight';

export interface CategoryDto {
  id: number;
  name: string;
}

export interface ProductDto {
  id: number;
  name: string;
  barcode: string | null;
  unitPrice: number;
  unitType: UnitType;
  taxRate: number;
  stock: number;
  isActive: boolean;
  category: CategoryDto;
}

export interface PaginatedResponse<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}
