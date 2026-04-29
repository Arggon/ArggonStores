export interface LoginRequest {
  username: string
  password: string
}

export interface User {
  id: string
  username: string
  fullName: string
  role: string
  storeId?: string | null
}

export interface LoginResponse {
  token: string
  user: User
}
