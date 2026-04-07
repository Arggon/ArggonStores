export const UnitType = {
  Unit: 0,
  Weight: 1,
} as const;

export type UnitType = typeof UnitType[keyof typeof UnitType];

export interface ApiResponse<T> {
  data: T;
  success: boolean;
  message?: string;
}

export interface PaginatedResponse<T> {
  data: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}
