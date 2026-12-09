export const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL || '').replace(/\/+$/, '')

export async function apiRequest(path, { method = 'GET', body, token, keycloak } = {}) {
  const headers = new Headers()
  if (keycloak?.authenticated) {
    await keycloak.updateToken(30)
    token = keycloak.token
  }
  if (token) headers.set('Authorization', `Bearer ${token}`)
  if (body && !(body instanceof FormData)) headers.set('Content-Type', 'application/json')

  const response = await fetch(`${API_BASE_URL}${path}`, { method, headers, body })
  if (response.status === 204) return null

  const contentType = response.headers.get('content-type') || ''
  const result = contentType.includes('application/json') ? await response.json() : await response.text()
  if (!response.ok) {
    const message = typeof result === 'string' ? result : result?.detail || result?.title || JSON.stringify(result)
    throw new Error(message || `HTTP ${response.status}`)
  }
  return result
}