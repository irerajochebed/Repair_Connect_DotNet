// Simple helper to talk to the ASP.NET Core Web API.
// Automatically sends cookies (credentials: "include") and CSRF tokens on POST/PUT/DELETE.

class ApiError extends Error {
  constructor(message, status, errors = {}) {
    super(message);
    this.status = status;
    this.errors = errors;
  }
}

async function fetchCsrfToken() {
  const res = await fetch('/api/auth/csrf', {
    credentials: 'include',
    cache: 'no-store',
    headers: { Accept: 'application/json' },
  });
  const data = await res.json().catch(() => null);
  if (!res.ok || !data?.requestToken) {
    throw new ApiError('Unable to verify this request. Refresh and try again.', res.status);
  }
  return data.requestToken;
}

async function request(path, method = 'GET', body = undefined) {
  const headers = { Accept: 'application/json' };

  if (method !== 'GET') {
    headers['X-CSRF-TOKEN'] = await fetchCsrfToken();
  }

  const isFormData = typeof FormData !== 'undefined' && body instanceof FormData;
  if (body !== undefined && !isFormData) {
    headers['Content-Type'] = 'application/json';
  }

  const response = await fetch(path, {
    method,
    credentials: 'include',
    cache: 'no-store',
    headers,
    body: body === undefined ? undefined : isFormData ? body : JSON.stringify(body),
  });

  if (response.status === 204) return null;

  const contentType = response.headers.get('content-type') || '';
  const data = contentType.includes('json') ? await response.json().catch(() => null) : null;

  if (!response.ok) {
    const errors = data?.errors || {};
    const firstFieldError = Object.values(errors).flat().find((v) => typeof v === 'string');
    const message = data?.detail || firstFieldError || data?.title || 'Request failed. Please try again.';
    throw new ApiError(message, response.status, errors);
  }

  return data;
}

export const api = {
  get: (path) => request(path, 'GET'),
  post: (path, body) => request(path, 'POST', body),
  postForm: (path, formData) => request(path, 'POST', formData),
  put: (path, body) => request(path, 'PUT', body),
  delete: (path) => request(path, 'DELETE'),
};

