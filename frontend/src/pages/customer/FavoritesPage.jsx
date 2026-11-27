import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Heart, HeartOff, LocateFixed } from 'lucide-react';
import http, { errorMessage } from '../../api/http';
import { useLocationPref } from '../../context/LocationContext';
import { useToast } from '../../context/ToastContext';
import { EmptyState, ErrorState, MarketCard, MarketGrid, MarketGridSkeleton } from '../../components/customer';

/** Hesaba bağlı favori marketler (farklı cihazda da aynı). */
export function Favorites() {
  const toast = useToast();
  const { location, useCurrent } = useLocationPref();
  const [list, setList] = useState(null);
  const [err, setErr] = useState('');
  const load = useCallback(() => { setErr(''); return http.get('/shop/favorites', { params: { lat: location?.lat, lng: location?.lng } })
    .then((r) => setList(r.data)).catch((e) => setErr(errorMessage(e))); }, [location]);
  useEffect(() => { load(); }, [load]);

  const remove = async (f) => {
    try { await http.delete(`/shop/favorites/${f.marketId}`); setList((l) => l.filter((x) => x.marketId !== f.marketId)); toast.success(`${f.name} favorilerden çıkarıldı.`); }
    catch (e) { toast.error(errorMessage(e)); }
  };

  return (
    <>
      <div className="d-flex justify-content-between align-items-end flex-wrap gap-2 mb-3">
        <div><h1 className="cx-page-title">Favorilerim</h1><p className="text-muted small mb-0">Hesabına kayıtlı; her cihazda aynı.</p></div>
        {list?.length > 0 && !location && (
          <button className="btn btn-outline-success btn-sm" onClick={async () => { const e = await useCurrent(); if (e) toast.error(e); }}>
            <LocateFixed size={15} className="me-1" aria-hidden="true" />Mesafeleri göster</button>
        )}
      </div>
      {err ? <ErrorState message={err} onRetry={load} /> : !list ? <MarketGridSkeleton count={3} /> : list.length === 0 ? (
        <EmptyState icon={Heart} title="Henüz favori marketin yok" action={<Link to="/marketler" className="btn btn-mg btn-sm">Marketleri keşfet</Link>}>
          Market kartlarındaki kalbe dokunarak sevdiğin marketleri buraya ekle.
        </EmptyState>
      ) : (
        <MarketGrid>
          {list.map((f) => {
            const unavailable = f.status.state === 'Unavailable';
            const m = { id: f.marketId, name: f.name, imageUrl: f.imageUrl, openStatus: f.status, averageRating: f.averageRating, reviewCount: f.reviewCount,
              district: f.district, addressLine: f.addressLine, distanceKm: f.distanceKm, isFavorite: true };
            return (
              <div className="col" key={f.marketId}>
                <MarketCard m={m} onFavoriteChange={(fav) => { if (!fav) setList((l) => l.filter((x) => x.marketId !== f.marketId)); }}
                  extra={
                    <div className="d-flex flex-column gap-2 mt-2" style={{ position: 'relative', zIndex: 2 }}>
                      {unavailable && <div className="alert alert-secondary small py-1 mb-0">Bu market şu anda hizmet vermiyor; sipariş verilemez.</div>}
                      <div className="d-flex gap-2">
                        {!unavailable && <Link to={`/market/${f.marketId}`} className="btn btn-mg btn-sm flex-fill">Marketi görüntüle</Link>}
                        <button className="btn btn-outline-danger btn-sm flex-fill" onClick={() => remove(f)}><HeartOff size={14} className="me-1" aria-hidden="true" />Favorilerden çıkar</button>
                      </div>
                    </div>
                  } />
              </div>
            );
          })}
        </MarketGrid>
      )}
    </>
  );
}
