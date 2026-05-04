export type FulfillmentMethod = 'Pickup' | 'Delivery';
export type EcommerceOrderStatus =
  | 'Draft'
  | 'PendingPayment'
  | 'Paid'
  | 'Cancelled'
  | 'Fulfilled';
export type PaymentStatus =
  | 'Pending'
  | 'Authorized'
  | 'Paid'
  | 'Failed'
  | 'Refunded'
  | 'Cancelled';

export interface StorefrontProduct {
  id: string;
  barcode: string;
  name: string;
  description?: string | null;
  price: number;
  basePrice?: number;
  taxRate: number;
  unitType: 'Unit' | 'Weight';
  categoryName?: string | null;
  availableStock: number;
  inStock: boolean;
}

export interface StorefrontCartItem {
  productId: string;
  productName: string;
  barcode: string;
  unitPrice: number;
  quantity: number;
  taxRate: number;
  lineSubTotal: number;
  lineTaxTotal: number;
  lineTotal: number;
}

export interface StorefrontCart {
  id: string;
  customerEmail?: string | null;
  subTotal: number;
  taxTotal: number;
  total: number;
  createdAt: string;
  updatedAt: string;
  items: StorefrontCartItem[];
}

export interface CreateOrUpdateCartRequest {
  cartId?: string;
  customerEmail?: string;
  items: Array<{
    productId: string;
    quantity: number;
  }>;
}

export interface CreateStoreOrderRequest {
  cartId: string;
  customerName: string;
  customerEmail: string;
  customerPhone?: string;
  fulfillmentMethod: FulfillmentMethod;
  shippingAddressLine1?: string;
  shippingAddressLine2?: string;
  city?: string;
  stateOrProvince?: string;
  postalCode?: string;
  notes?: string;
}

export interface StorefrontOrderItem {
  productId: string;
  productName: string;
  barcode: string;
  unitPrice: number;
  quantity: number;
  taxRate: number;
  lineSubTotal: number;
  lineTaxTotal: number;
  lineTotal: number;
}

export interface StorefrontOrder {
  id: string;
  orderToken?: string;
  sourceCartId: string;
  customerName: string;
  customerEmail: string;
  customerPhone?: string | null;
  fulfillmentMethod: FulfillmentMethod;
  shippingAddressLine1?: string | null;
  shippingAddressLine2?: string | null;
  city?: string | null;
  stateOrProvince?: string | null;
  postalCode?: string | null;
  notes?: string | null;
  subTotal: number;
  taxTotal: number;
  total: number;
  status: EcommerceOrderStatus;
  paymentStatus: PaymentStatus;
  createdAt: string;
  updatedAt: string;
  paidAt?: string | null;
  processedBy?: string | null;
  items: StorefrontOrderItem[];
}

export interface StoreCartLine {
  product: StorefrontProduct;
  quantity: number;
}
