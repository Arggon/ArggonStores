const baseUrl = '/api'

export class ApiError extends Error {
  status: number

  constructor(status: number, message: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

function getToken(): string | null { return localStorage.getItem('pos_token') }

async function fetchWithAuth(url: string, options: RequestInit = {}) {
  const res = await fetch(`${baseUrl}${url}`, {
    ...options,
    headers: {
      ...(options.headers ?? {}),
      Authorization: `Bearer ${getToken()}`,
    },
  })

  if (res.status === 401) {
    window.location.href = '/login'
    throw new Error('Unauthorized')
  }

  if (!res.ok) throw new ApiError(res.status, await res.text())

  return res
}

async function get<T>(url: string): Promise<T> {
  const res = await fetchWithAuth(url, { method: 'GET' })
  return res.json()
}

async function post<T>(url: string, body: unknown): Promise<T> {
  const res = await fetchWithAuth(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
  return res.json()
}

async function put<T>(url: string, body: unknown): Promise<T> {
  const res = await fetchWithAuth(url, { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
  return res.json()
}

async function del(url: string): Promise<void> {
  await fetchWithAuth(url, { method: 'DELETE' })
}

export const apiClient = { get, post, put, del }
