(function (global) {
  const DEFAULT_API_BASE = 'http://localhost:5129/api';

  function getBaseUrl() {
    return (
      global.API_BASE_URL ||
      localStorage.getItem('apiBaseUrl') ||
      DEFAULT_API_BASE
    );
  }

  function getToken() {
    return localStorage.getItem('authToken') || '';
  }

  function setAuth(token, user) {
    if (token) localStorage.setItem('authToken', token);
    if (user) localStorage.setItem('currentUser', JSON.stringify(user));
  }

  function clearAuth() {
    localStorage.removeItem('authToken');
    localStorage.removeItem('currentUser');
    localStorage.removeItem('huSessionToken');
  }

  function getCurrentUser() {
    try {
      const raw = localStorage.getItem('currentUser');
      return raw ? JSON.parse(raw) : null;
    } catch {
      return null;
    }
  }

  function getActivePlanId() {
    return localStorage.getItem('activePlanId') || '';
  }

  function setActivePlanId(planId) {
    if (planId) localStorage.setItem('activePlanId', planId);
  }

  function buildHeaders(extraHeaders = {}, isFormData = false) {
    const headers = { ...extraHeaders };
    const token = getToken();
    if (token) {
      headers.Authorization = `Bearer ${token}`;
    }
    const huSession = localStorage.getItem('huSessionToken');
    if (huSession && !headers['X-Hu-Session']) {
      headers['X-Hu-Session'] = huSession;
    }
    if (!isFormData && !headers['Content-Type']) {
      headers['Content-Type'] = 'application/json';
    }
    return headers;
  }

  async function request(path, options = {}) {
    const isFormData = options.body instanceof FormData;
    const response = await fetch(`${getBaseUrl()}${path}`, {
      ...options,
      headers: buildHeaders(options.headers || {}, isFormData),
    });

    const contentType = response.headers.get('content-type') || '';
    const data = contentType.includes('application/json')
      ? await response.json().catch(() => null)
      : await response.text().catch(() => '');

    if (!response.ok) {
      const errMsg =
        data?.error?.message ||
        data?.message ||
        (typeof data === 'string' && data) ||
        `Request failed (${response.status})`;
      const err = new Error(errMsg);
      err.status = response.status;
      err.code = data?.error?.code || null;
      err.payload = data;
      throw err;
    }

    return data;
  }

  global.ApiClient = {
    getBaseUrl,
    getToken,
    setAuth,
    clearAuth,
    getCurrentUser,
    getActivePlanId,
    setActivePlanId,
    request,
  };
})(window);
