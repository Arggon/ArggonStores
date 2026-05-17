const baseUrl = import.meta.env.VITE_API_URL ?? '/api'

export interface RegisterStoreRequest {
  name: string
  subdomain: string
  address: string
  phone?: string
  email?: string
  hours?: string
  ownerUsername: string
  ownerPassword: string
}

export interface RegisterStoreResponse {
  storeId: string
  userId: string
}

export class ApiError extends Error {
  status: number

  constructor(status: number, message: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

function getToken(): string | null { return localStorage.getItem('pos_token') }

async function request(url: string, options: RequestInit = {}, includeAuth = true, redirectOnUnauthorized = true) {
  const authHeader: Record<string, string> =
    includeAuth && getToken() ? { Authorization: `Bearer ${getToken()}` } : {}
  const res = await fetch(`${baseUrl}${url}`, {
    ...options,
    headers: {
      ...(options.headers ?? {}),
      ...authHeader,
    },
  })

  if (redirectOnUnauthorized && res.status === 401) {
    window.location.href = '/login'
    throw new Error('Unauthorized')
  }

  if (!res.ok) throw new ApiError(res.status, await res.text())

  return res
}

async function get<T>(url: string): Promise<T> {
  const res = await request(url, { method: 'GET' })
  return res.json()
}

async function post<T>(url: string, body: unknown): Promise<T> {
  const res = await request(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
  return res.json()
}

async function put<T>(url: string, body: unknown): Promise<T> {
  const res = await request(url, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
  return res.json()
}

async function del(url: string): Promise<void> {
  await request(url, { method: 'DELETE' })
}

export const apiClient = { get, post, put, del }

async function publicGet<T>(url: string): Promise<T> {
  const res = await request(url, { method: 'GET' }, false, false)
  return res.json()
}

async function publicPost<T>(url: string, body: unknown): Promise<T> {
  const res = await request(
    url,
    { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) },
    false,
    false,
  )
  return res.json()
}

export async function registerStore(data: RegisterStoreRequest): Promise<RegisterStoreResponse> {
  return publicPost('/stores/register', data)
}

export const publicApiClient = { get: publicGet, post: publicPost, registerStore }

export async function publicPostWithHeaders<T>(url: string, body: unknown, headers: Record<string, string> = {}): Promise<T> {
  const res = await request(
    url,
    { method: 'POST', headers: { 'Content-Type': 'application/json', ...headers }, body: JSON.stringify(body) },
    false,
    false,
  )
  return res.json()
}

export async function publicGetWithHeaders<T>(url: string, headers: Record<string, string> = {}): Promise<T> {
  const res = await request(
    url,
    { method: 'GET', headers: { ...headers } },
    false,
    false,
  )
  return res.json()
}
