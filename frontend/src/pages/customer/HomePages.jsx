import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Bike, ChevronRight, Clock, Heart, LocateFixed, MapPin, PackageSearch, ShieldCheck, ShoppingCart, Store } from 'lucide-react';
import http, { errorMessage } from '../../api/http';
import { useAuth } from '../../context/AuthContext';
import { useCart } from '../../context/CartContext';
import { useLocationPref } from '../../context/LocationContext';
import { useToast } from '../../context/ToastContext';
import { useConfirm } from '../../context/ConfirmContext';
import {
  CategoryRail, EmptyState, ErrorState, HeroArt, MarketCard, MarketGrid, MarketGridSkeleton, Section, StatusPill
} from '../../components/customer';
import { ActiveOrders } from '../../components/orderTracking';
import { money, qty, unitLabel } from '../../utils';

/** Market listesi (konum seçiliyse mesafeye göre sıralı). */
function useMarkets(search) {
  const { location } = useLocationPref();
  const [markets, setMarkets] = useState(null);
  const [err, setErr] = useState('');
  const load = useCallback(() => {
    setErr('');
    return http.get('/shop/markets', { params: { search: search || undefined, lat: location?.lat, lng: location?.lng } })
      .then((r) => setMarkets(r.data)).catch((e) => setErr(errorMessage(e)));
  }, [search, location]);
  useEffect(() => { const t = setTimeout(load, search ? 250 : 0); return () => clearTimeout(t); }, [load, search]);
  return { markets, err, load, setMarkets };
}

/* =====================================================================
   ANA SAYFA
   ===================================================================== */
export function Home() {
  const { user } = useAuth();
  const { location, useCurrent } = useLocationPref();
  const toast = useToast();
  const isCustomer = !!user?.roles.includes('Customer');
  const { markets, err, load, setMarkets } = useMarkets('');
  const [favs, setFavs] = useState(null);
  const loadFavs = useCallback(() => { if (isCustomer) http.get('/shop/favorites').then((r) => setFavs(r.data)).catch(() => setFavs([])); }, [isCustomer]);
  useEffect(() => { loadFavs(); }, [loadFavs]);

  // Kalp değişince iki listeyi de güncel tut
  const onFav = (id) => (fav) => {
    setMarkets((ms) => ms?.map((m) => (m.id === id ? { ...m, isFavorite: fav } : m)));
    loadFavs();
  };
  const favCards = useMemo(() => (favs ?? []).map((f) => ({
    id: f.marketId, name: f.name, imageUrl: f.imageUrl, openStatus: f.status, averageRating: f.averageRating, reviewCount: f.reviewCount,
    district: f.district, addressLine: f.addressLine, distanceKm: f.distanceKm, isFavorite: true
  })), [favs]);
  const nearby = (markets ?? []).slice(0, 6);
  const firstName = user?.fullName?.split(' ')[0];

  return (
    <>
      <section className="cx-hero" aria-labelledby="hero-title">
        <div style={{ position: 'relative', zIndex: 1 }}>
          {firstName && <div className="small fw-semibold mb-2" style={{ color: 'rgba(255,255,255,.85)' }}>Merhaba {firstName} 👋</div>}
          <h1 id="hero-title">Mahalle marketin artık cebinde!</h1>
          <p>İhtiyacın olan ürünleri seç, ister marketten hazır teslim al ister kapına gelsin.</p>
          <div className="cx-hero-actions">
            <Link to="/marketler?hizmet=gelal" className="cx-mode-btn primary">
              <span className="cx-mode-icon"><Store size={20} aria-hidden="true" /></span>
              <span>Gel-Al<small>Sıra beklemeden hazır teslim al</small></span>
            </Link>
            <Link to="/marketler?hizmet=teslimat" className="cx-mode-btn secondary">
              <span className="cx-mode-icon"><Bike size={20} aria-hidden="true" /></span>
              <span>Eve Teslimat<small>Marketin kendi kuryesiyle</small></span>
            </Link>
          </div>
          <div className="cx-hero-points">
            <span><ShieldCheck size={15} aria-hidden="true" />Güvenli online ödeme</span>
            <span><Clock size={15} aria-hidden="true" />Canlı sipariş takibi</span>
            <span><MapPin size={15} aria-hidden="true" />Mahallendeki marketler</span>
          </div>
        </div>
        <HeroArt />
      </section>

      {isCustomer && <ActiveOrders />}

      <Section id="cats" title="Kategoriler" subtitle="Tüm marketlerde stoktaki ürünleri listele.">
        <CategoryRail />
      </Section>

      <Section id="nearby" title={location ? 'Yakındaki marketler' : 'Marketler'}
        subtitle={location ? `${location.label} konumuna göre sıralandı.` : 'Konumunu seçersen sana en yakın marketleri öne çıkarırız.'}
        action={<div className="d-flex gap-2 align-items-center">
          {!location && <button className="btn btn-outline-success btn-sm" onClick={async () => { const e = await useCurrent(); if (e) toast.error(e); }}>
            <LocateFixed size={15} className="me-1" aria-hidden="true" />Konumumu kullan</button>}
          <Link to="/marketler" className="cx-link-more">Tümü <ChevronRight size={16} aria-hidden="true" /></Link></div>}>
        {err ? <ErrorState message={err} onRetry={load} /> : !markets ? <MarketGridSkeleton /> : nearby.length === 0
          ? <EmptyState icon={Store} title="Henüz market yok">Platformda onaylanmış market bulunmuyor.</EmptyState>
          : <MarketGrid>{nearby.map((m) => <div className="col" key={m.id}><MarketCard m={m} onFavoriteChange={onFav(m.id)} /></div>)}</MarketGrid>}
      </Section>

      {isCustomer && (
        <Section id="favs" title="Favori marketlerin" action={favCards.length > 0 && <Link to="/favorilerim" className="cx-link-more">Tümü <ChevronRight size={16} aria-hidden="true" /></Link>}>
          {favs === null ? <MarketGridSkeleton count={3} /> : favCards.length === 0 ? (
            <EmptyState icon={Heart} title="Henüz favori marketin yok" action={<Link to="/marketler" className="btn btn-mg btn-sm">Marketleri keşfet</Link>}>
              Sevdiğin marketlerin kartındaki kalbe dokun; burada hızlıca ulaş.
            </EmptyState>
          ) : <MarketGrid>{favCards.slice(0, 3).map((m) => <div className="col" key={m.id}><MarketCard m={m} onFavoriteChange={onFav(m.id)} /></div>)}</MarketGrid>}
        </Section>
      )}
    </>
  );
}

/* =====================================================================
   MARKETLER (arama + filtre)
   ===================================================================== */
export function Markets() {
  const [params, setParams] = useSearchParams();
  const service = params.get('hizmet') ?? '';
  const [search, setSearch] = useState(params.get('q') ?? '');
  const [openOnly, setOpenOnly] = useState(false);
  const { location } = useLocationPref();
  const { markets, err, load, setMarkets } = useMarkets(search.trim());
  const shown = (markets ?? []).filter((m) =>
    (service !== 'teslimat' || m.homeDeliveryEnabled) && (service !== 'gelal' || m.pickupEnabled) && (!openOnly || m.openStatus?.canOrder));
  const setService = (v) => setParams((p) => { const n = new URLSearchParams(p); if (v) n.set('hizmet', v); else n.delete('hizmet'); return n; }, { replace: true });
  const Chip = ({ active, onClick, children }) => <button type="button" className="cx-chip" aria-pressed={active} onClick={onClick}>{children}</button>;
  return (
    <>
      <h1 className="cx-page-title">Marketler</h1>
      <p className="text-muted small mb-3">{location ? `${location.label} konumuna en yakın marketler önce.` : 'Konum seçersen marketler mesafeye göre sıralanır.'}</p>
      <div className="d-flex flex-wrap gap-2 align-items-center mb-3">
        <div className="cx-search" style={{ maxWidth: 360, flex: '1 1 220px' }}>
          <Store size={18} className="cx-search-icon" aria-hidden="true" />
          <input type="search" className="form-control" placeholder="Market, ilçe veya il ara" aria-label="Market ara" value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        <div className="d-flex flex-wrap gap-2" role="group" aria-label="Hizmet filtresi">
          <Chip active={!service} onClick={() => setService('')}>Tümü</Chip>
          <Chip active={service === 'gelal'} onClick={() => setService('gelal')}><Store size={15} aria-hidden="true" />Gel-Al</Chip>
          <Chip active={service === 'teslimat'} onClick={() => setService('teslimat')}><Bike size={15} aria-hidden="true" />Eve Teslimat</Chip>
          <Chip active={openOnly} onClick={() => setOpenOnly(!openOnly)}><Clock size={15} aria-hidden="true" />Şu an açık</Chip>
        </div>
      </div>
      {service === 'gelal' && <div className="alert alert-light border small py-2">Gel-Al siparişlerinde ödeme uygulamadan online yapılır; siparişin hazır olunca marketten teslim alırsın.</div>}
      {service === 'teslimat' && <div className="alert alert-light border small py-2">Eve teslimat, kendi kuryesi olan marketlerde kayıtlı adresine yapılır. Ödeme online, kapıda nakit veya kartla.</div>}
      {err ? <ErrorState message={err} onRetry={load} /> : !markets ? <MarketGridSkeleton count={6} /> : shown.length === 0
        ? <EmptyState icon={Store} title="Uygun market bulunamadı">Filtreleri değiştirmeyi veya farklı bir arama yapmayı dene.</EmptyState>
        : <MarketGrid>{shown.map((m) => <div className="col" key={m.id}><MarketCard m={m}
            onFavoriteChange={(fav) => setMarkets((ms) => ms.map((x) => (x.id === m.id ? { ...x, isFavorite: fav } : x)))} /></div>)}</MarketGrid>}
    </>
  );
}

/* =====================================================================
   ARAMA / KATEGORİ: ürünler (tüm marketler) + eşleşen marketler
   ===================================================================== */
export function SearchPage() {
  const [params] = useSearchParams();
  const q = (params.get('q') ?? '').trim();
  const categoryId = params.get('kategori');
  const categoryName = params.get('ad');
  const { location } = useLocationPref();
  const cart = useCart();
  const toast = useToast();
  const confirm = useConfirm();
  const [products, setProducts] = useState(null);
  const [err, setErr] = useState('');
  const { markets } = useMarkets(q);

  const load = useCallback(() => {
    setErr(''); setProducts(null);
    http.get('/shop/products/search', { params: { q: q || undefined, categoryId: categoryId || undefined, lat: location?.lat, lng: location?.lng } })
      .then((r) => setProducts(r.data)).catch((e) => setErr(errorMessage(e)));
  }, [q, categoryId, location]);
  useEffect(() => { load(); }, [load]);

  const add = async (p) => {
    if (!p.marketCanOrder) return toast.error(`${p.marketName} şu anda sipariş almıyor.`);
    if (cart.cart.market && cart.cart.market.id !== p.marketId && cart.cart.items.length > 0 &&
        !(await confirm({ title: 'Sepet değişecek', message: `Sepetinizde "${cart.cart.market.name}" marketinden ürünler var. Sepet boşaltılıp ${p.marketName} marketine geçilsin mi?`, confirmText: 'Sepeti boşalt ve ekle', danger: false }))) return;
    if (cart.cart.market && cart.cart.market.id !== p.marketId) cart.clear();
    cart.add({ id: p.marketId, name: p.marketName }, { marketProductId: p.marketProductId, name: p.name, unit: p.unit, price: p.price }, p.unit === 'Kilogram' ? 0.5 : 1);
    toast.success(`${p.name} sepete eklendi.`);
  };

  const title = categoryName ?? (q ? `"${q}" için sonuçlar` : 'Arama');
  const matchedMarkets = q ? (markets ?? []) : [];
  return (
    <>
      <h1 className="cx-page-title">{title}</h1>
      <p className="text-muted small mb-3">Stokta olan ürünler; açık ve sana yakın marketler önce gösterilir.</p>
      {!q && !categoryId && <EmptyState icon={PackageSearch} title="Ne aramıştın?">Üstteki arama çubuğuna ürün veya market adı yaz ya da bir kategori seç.</EmptyState>}

      {matchedMarkets.length > 0 && (
        <Section id="m-results" title="Marketler">
          <MarketGrid>{matchedMarkets.slice(0, 3).map((m) => <div className="col" key={m.id}><MarketCard m={m} /></div>)}</MarketGrid>
        </Section>
      )}

      {(q || categoryId) && (
        <Section id="p-results" title="Ürünler">
          {err ? <ErrorState message={err} onRetry={load} /> : !products ? (
            <div className="row g-3 row-cols-2 row-cols-md-3 row-cols-xl-4">{Array.from({ length: 8 }).map((_, i) => <div className="col" key={i}><div className="cx-skel" style={{ height: 230, borderRadius: 16 }} /></div>)}</div>
          ) : products.length === 0 ? (
            <EmptyState icon={PackageSearch} title="Ürün bulunamadı">Stokta eşleşen ürün yok. Farklı bir kelime dene.</EmptyState>
          ) : (
            <div className="row g-3 row-cols-2 row-cols-md-3 row-cols-xl-4">
              {products.map((p) => (
                <div className="col" key={p.marketProductId}>
                  <div className="cx-product">
                    <div className="cx-product-img">{p.imageUrl ? <img src={p.imageUrl} alt="" loading="lazy" /> : <ShoppingCart size={36} aria-hidden="true" />}</div>
                    <div className="cx-product-body">
                      <div className="small text-muted">{p.categoryName}</div>
                      <div className="fw-bold lh-sm">{p.name}</div>
                      {p.brandName && <div className="small text-muted">{p.brandName}</div>}
                      <div className="cx-price mt-1">{money(p.price)} <span className="small fw-normal text-muted">/ {unitLabel(p.unit)}</span></div>
                      <Link to={`/market/${p.marketId}`} className="small text-decoration-none d-flex align-items-center gap-1 mt-1" style={{ minWidth: 0 }}>
                        <Store size={13} aria-hidden="true" /><span className="text-truncate">{p.marketName}</span>
                        {p.distanceKm != null && <span className="text-muted text-nowrap">· {p.distanceKm} km</span>}
                      </Link>
                      <div className="small text-muted">Stok: {qty(p.available, p.unit)}{p.unit !== 'Kilogram' && ' adet'}</div>
                      <div className="mt-auto pt-2">
                        {p.marketCanOrder
                          ? <button className="btn btn-mg btn-sm w-100" onClick={() => add(p)}><ShoppingCart size={14} className="me-1" aria-hidden="true" />Sepete ekle</button>
                          : <div className="d-flex justify-content-center"><StatusPill status={{ state: 'Closed', label: 'Market şu an kapalı' }} /></div>}
                      </div>
                    </div>
                  </div>
                </div>
              ))}
            </div>
          )}
        </Section>
      )}
    </>
  );
}
