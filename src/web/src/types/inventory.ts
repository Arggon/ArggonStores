import type { ProductDto, PaginatedResponse, UnitType } from './product';

export type { ProductDto, PaginatedResponse };

export interface ProductDetailDto {
  id: string;
  barcode: string | null;
  name: string;
  description: string | null;
  price: number;
  unitType: UnitType;
  taxRate: number;
  categoryId: string;
  categoryName: string | null;
  stock: number;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface CreateProductRequest {
  barcode: string;
  name: string;
  description: string | null;
  price: number;
  unitType: UnitType;
  taxRate: number;
  categoryId: string;
  stock: number;
}

export interface UpdateProductRequest {
  barcode: string;
  name: string;
  description: string | null;
  price: number;
  unitType: UnitType;
  taxRate: number;
  categoryId: string;
  stock: number;
}

export interface CategoryListDto {
  id: string;
  name: string;
  parentCategoryId: string | null;
  parentName: string | null;
  productCount: number;
}

export interface CreateCategoryRequest {
  name: string;
  parentCategoryId: string | null;
}

export interface UpdateCategoryRequest {
  name: string;
  parentCategoryId: string | null;
}
