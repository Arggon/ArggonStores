export interface SaleItem {
  id: string
  productId: string
  productName: string
  barcode: string
  unitPrice: number
  quantity: number
  taxRate: number
  lineTotal: number
  weight?: number | null
}

export interface Sale {
  id: string
  externalId: string
  receiptNumber: string
  cashierId: string
  subTotal: number
  taxTotal: number
  total: number
  cashTendered: number
  changeGiven: number
  createdAt: string
  items: SaleItem[]
}

export interface CreateSaleItemRequest {
  productId: string
  quantity: number
  weight?: number | null
}

export interface CreateSaleRequest {
  externalId: string
  cashierId: string
  cashTendered: number
  items: CreateSaleItemRequest[]
}

export interface CreateSaleResponse {
  id: string
  externalId: string
  receiptNumber: string
  total: number
  change: number
}
