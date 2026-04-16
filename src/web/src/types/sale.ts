export interface SaleItem {
  id: string
  productId: string
  productName: string
  barcode: string
  unitPrice: number
  quantity: number
  taxRate: number
  lineTotal: number
}

export interface Sale {
  id: string
  externalId: string
  receiptNumber: string
  cashierName: string
  subTotal: number
  taxTotal: number
  total: number
  cashTendered: number
  changeGiven: number
  status: string
  createdAt: string
  items: SaleItem[]
  source?: string
}

export interface CreateSaleItemRequest {
  productId: string
  quantity: number
}

export interface CreateSaleRequest {
  externalId: string
  cashTendered: number
  items: CreateSaleItemRequest[]
}

export interface CreateSaleResponse {
  id: string
  externalId: string
  receiptNumber: string
  items: SaleItem[]
  subTotal: number
  taxTotal: number
  total: number
  cashTendered: number
  changeGiven: number
  cashierName: string
  createdAt: string
}

export interface SalesStats {
  totalRevenue: number
  transactionCount: number
  averageSale: number
  revenueChangePercent: number | null
  transactionChangePercent: number | null
  avgSaleChangePercent: number | null
  lowStockCount: number
}
