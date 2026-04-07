import type { UnitType } from './product';

export interface CartItem {
  productId: number | string;
  productName: string;
  barcode: string | null;
  unitType: UnitType;
  unitPrice: number;
  taxRate: number;
  quantity: number;
  weight?: number;
  lineTotal: number;
}
