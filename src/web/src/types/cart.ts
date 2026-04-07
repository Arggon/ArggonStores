export interface CartItem {
  productId: string
  barcode: string
  name: string
  unitPrice: number
  quantity: number
  weight?: number | null
  lineTotal: number
}
