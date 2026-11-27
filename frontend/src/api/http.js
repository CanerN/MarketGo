import axios from 'axios';

let accessToken = null;
let onSessionLost = () => {};
let onTokenRefreshed = () => {};

export const setAccessToken = (t) => { accessToken = t; };
export const setSessionLostHandler = (fn) => { onSessionLost = fn; };
export const setTokenRefreshedHandler = (fn) => { onTokenRefreshed = fn; };

const http = axios.create({ baseURL: '/api', withCredentials: true });

http.interceptors.request.use((cfg) => {
  if (accessToken) cfg.headers.Authorization = `Bearer ${accessToken}`;
  return cfg;
});

// Eşzamanlı isteklerde TEK refresh çağrısı (refresh token rotasyonu yüzünden şart)
let refreshPromise = null;
export function refreshSession() {
  if (!refreshPromise) {
    refreshPromise = axios
      .post('/api/auth/refresh', null, { withCredentials: true })
      .then((r) => r.data)
      .finally(() => { refreshPromise = null; });
  }
  return refreshPromise;
}

http.interceptors.response.use(
  (r) => r,
  async (err) => {
    const orig = err.config;
    const noRetry = ['/auth/login', '/auth/refresh', '/auth/logout', '/auth/register', '/auth/email-code'].some((p) => orig?.url?.startsWith(p));
    if (err.response?.status === 401 && orig && !orig._retry && !noRetry) {
      orig._retry = true;
      try {
        const data = await refreshSession();
        setAccessToken(data.accessToken);
        onTokenRefreshed(data);
        orig.headers.Authorization = `Bearer ${data.accessToken}`;
        return http(orig);
      } catch {
        setAccessToken(null);
        onSessionLost();
      }
    }
    return Promise.reject(err);
  }
);

export function errorMessage(err) {
  const d = err?.response?.data;
  if (d?.errors) return Object.values(d.errors).flat().join(' ');
  if (d?.title) return d.title;
  if (err?.response?.status === 429) return 'Çok fazla deneme yaptınız, biraz bekleyin.';
  if (!err?.response) return 'Sunucuya ulaşılamadı. API çalışıyor mu?';
  return 'Bir hata oluştu.';
}

export default http;
