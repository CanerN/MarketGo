import { createContext, useCallback, useContext, useState } from 'react';

const LocationContext = createContext(null);
export const useLocationPref = () => useContext(LocationContext);
const KEY = 'marketgo_location';

function load() {
  try { const v = JSON.parse(localStorage.getItem(KEY)); return v && typeof v.lat === 'number' && typeof v.lng === 'number' ? v : null; } catch { return null; }
}

/**
 * Müşterinin seçtiği konum (mevcut konum ya da kayıtlı adres). Yalnızca bu tarayıcıda tutulur ve
 * marketlerin mesafeye göre sıralanması için kullanılır. Teslimat adresi seçimi bundan bağımsızdır (sepette yapılır).
 */
export function LocationProvider({ children }) {
  const [location, setLoc] = useState(load);
  const setLocation = useCallback((v) => {
    setLoc(v);
    try { if (v) localStorage.setItem(KEY, JSON.stringify(v)); else localStorage.removeItem(KEY); } catch { /* yoksay */ }
  }, []);

  /** Tarayıcı konumunu ister. Başarılıysa kaydeder; hata mesajını döndürür. */
  const useCurrent = useCallback(() => new Promise((resolve) => {
    if (!window.isSecureContext || !navigator.geolocation) return resolve('Konum yalnızca HTTPS veya localhost üzerinde kullanılabilir.');
    navigator.geolocation.getCurrentPosition(
      (p) => { setLocation({ label: 'Mevcut konumum', lat: p.coords.latitude, lng: p.coords.longitude, source: 'gps' }); resolve(null); },
      (e) => resolve(e.code === 1 ? 'Konum izni verilmedi.' : 'Konum alınamadı.'),
      { enableHighAccuracy: false, timeout: 12000, maximumAge: 300000 });
  }), [setLocation]);

  return <LocationContext.Provider value={{ location, setLocation, useCurrent }}>{children}</LocationContext.Provider>;
}
