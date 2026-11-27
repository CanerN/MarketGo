import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  AlertTriangle, Apple, Bike, Clock, Cookie, CupSoda, MapPin, Milk, PackageSearch, PawPrint, RefreshCw, Sparkles, SprayCan, Star,
  Store, Wheat
} from 'lucide-react';
import http from '../api/http';
import { FavoriteButton } from './engagement';

/* =====================================================================
   Görseller (yerel SVG; harici görsel / sahte içerik yok)
   ===================================================================== */
const COVER_THEMES = [
  ['#159B62', '#075C39', '#F5A623'], ['#1E8A68', '#0B4D3A', '#F7C35C'], ['#2A9D72', '#0D5E44', '#F28C38']
];

/** Görseli olmayan marketler için varsayılan kapak: dükkân cephesi + tente. */
export function MarketCover({ id = 0, name = '' }) {
  const [a, b, c] = COVER_THEMES[Math.abs(Number(id)) % COVER_THEMES.length];
  const gid = `cv${id}`;
  return (
    <svg className="cx-cover-art" viewBox="0 0 320 180" preserveAspectRatio="xMidYMid slice" role="img" aria-label={`${name} varsayılan görsel`}>
      <defs>
        <linearGradient id={`${gid}g`} x1="0" y1="0" x2="1" y2="1"><stop offset="0" stopColor={a} /><stop offset="1" stopColor={b} /></linearGradient>
        <pattern id={`${gid}s`} width="36" height="40" patternUnits="userSpaceOnUse"><rect width="18" height="40" fill="#fff" /><rect x="18" width="18" height="40" fill={c} /></pattern>
      </defs>
      <rect width="320" height="180" fill={`url(#${gid}g)`} />
      <circle cx="280" cy="30" r="60" fill="#fff" opacity=".07" /><circle cx="30" cy="170" r="70" fill="#fff" opacity=".06" />
      <rect x="78" y="70" width="164" height="110" rx="6" fill="#F7F9F8" />
      <path d="M68 52h184l-6 30H74z" fill={`url(#${gid}s)`} />
      <path d="M74 82q11 12 22 0q11 12 22 0q11 12 22 0q11 12 22 0q11 12 22 0q11 12 22 0q11 12 22 0q10 11 18 0" fill="none" stroke="#fff" strokeWidth="3" opacity=".9" />
      <rect x="96" y="104" width="56" height="76" rx="4" fill={b} opacity=".85" />
      <rect x="166" y="104" width="58" height="42" rx="4" fill="#CFE9DC" />
      <rect x="172" y="122" width="12" height="18" rx="2" fill={c} /><rect x="188" y="116" width="12" height="24" rx="2" fill={a} /><rect x="204" y="126" width="12" height="14" rx="2" fill="#fff" />
      <circle cx="141" cy="144" r="3" fill="#fff" />
      <rect x="120" y="58" width="80" height="18" rx="9" fill="#fff" opacity=".95" />
      <text x="160" y="71" textAnchor="middle" fontFamily="Plus Jakarta Sans, sans-serif" fontWeight="800" fontSize="10" fill={b}>MARKET</text>
    </svg>
  );
}

/** Karşılama alanı çizimi: market, alışveriş çantası ve kurye. */
export function HeroArt() {
  return (
    <svg className="cx-hero-art" viewBox="0 0 420 300" aria-hidden="true">
      <circle cx="300" cy="140" r="130" fill="#fff" opacity=".08" />
      <rect x="150" y="96" width="210" height="190" rx="10" fill="#F7F9F8" />
      <path d="M138 70h234l-8 40H146z" fill="#F5A623" />
      <path d="M138 70h39l-4 40h-27zM216 70h39l-2 40h-35zM294 70h39l1 40h-37z" fill="#fff" />
      <rect x="170" y="130" width="70" height="156" rx="6" fill="#075C39" />
      <circle cx="226" cy="210" r="4" fill="#F5A623" />
      <rect x="258" y="130" width="84" height="64" rx="6" fill="#CFE9DC" />
      <rect x="268" y="154" width="16" height="32" rx="3" fill="#159B62" /><rect x="290" y="146" width="16" height="40" rx="3" fill="#F5A623" /><rect x="312" y="160" width="18" height="26" rx="3" fill="#fff" />
      <g transform="translate(40 150)">
        <path d="M20 40h86l-10 96H30z" fill="#fff" /><path d="M42 40c0-26 42-26 42 0" fill="none" stroke="#fff" strokeWidth="7" strokeLinecap="round" />
        <rect x="38" y="62" width="14" height="38" rx="3" fill="#159B62" /><circle cx="76" cy="76" r="14" fill="#F5A623" /><rect x="60" y="94" width="30" height="16" rx="4" fill="#075C39" />
      </g>
      <g transform="translate(250 226)" fill="none" stroke="#fff" strokeWidth="7" strokeLinecap="round">
        <circle cx="20" cy="50" r="17" /><circle cx="118" cy="50" r="17" /><path d="M20 50l26-36h46l26 36M60 14l-8-14h-14" />
      </g>
    </svg>
  );
}

/* =====================================================================
   Durum gösterimleri
   ===================================================================== */
export function StatusPill({ status }) {
  if (!status) return null;
  const cls = status.state === 'Open' ? 'open' : status.state === 'Closed' || status.state === 'Unavailable' ? 'closed' : 'warn';
  return <span className={`cx-pill ${cls}`}><span className="cx-dot" />{status.label}</span>;
}

export function RatingText({ average, count }) {
  if (!count) return <span className="cx-meta">Yeni · henüz puan yok</span>;
  return (
    <span className="cx-meta">
      <span className="cx-rating"><Star size={14} aria-hidden="true" />{Number(average).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })}</span>
      <span>({count} değerlendirme)</span>
    </span>
  );
}

/** "Kadıköy · Caferağa Mah." — adresin ilk parçası mahalle/sokak bilgisidir. */
const placeLine = (m) => [m.district, (m.addressLine ?? '').split(',')[0]?.trim()].filter(Boolean).join(' · ');

/**
 * Market kartı. Kartın tamamı tıklanabilir (başlıktaki bağlantı "stretched-link"); favori düğmesi üstte durur ve
 * kendi işini yapar, sayfaya yönlendirmez. Klavye ile başlık bağlantısına ve favori düğmesine ayrı ayrı gelinir.
 */
export function MarketCard({ m, onFavoriteChange, extra }) {
  const s = m.openStatus ?? m.status;
  return (
    <article className="cx-market">
      <div className="cx-cover">
        {m.imageUrl ? <img src={m.imageUrl} alt="" loading="lazy" /> : <MarketCover id={m.id} name={m.name} />}
        <div className="cx-cover-badges"><StatusPill status={s} /></div>
        <div className="cx-fav"><FavoriteButton marketId={m.id} isFavorite={m.isFavorite} onChange={onFavoriteChange} /></div>
      </div>
      <div className="cx-market-body">
        <h3 className="cx-market-title"><Link to={`/market/${m.id}`} className="stretched-link">{m.name}</Link></h3>
        <RatingText average={m.averageRating} count={m.reviewCount} />
        <span className="cx-meta"><MapPin size={14} aria-hidden="true" /><span className="cx-truncate">{placeLine(m)}</span>
          {m.distanceKm != null && <strong className="ms-auto text-nowrap" style={{ color: 'var(--mg-dark)' }}>{m.distanceKm.toLocaleString('tr-TR')} km</strong>}</span>
        {s?.detail && <span className="cx-meta"><Clock size={14} aria-hidden="true" />{s.detail}</span>}
        {extra}
        {(m.pickupEnabled !== undefined || m.homeDeliveryEnabled !== undefined) && (
          <div className="cx-tags">
            {m.pickupEnabled !== false && <span className="cx-tag"><Store size={12} aria-hidden="true" />Gel-Al</span>}
            {m.homeDeliveryEnabled && <span className="cx-tag delivery"><Bike size={12} aria-hidden="true" />Eve Teslimat</span>}
          </div>
        )}
      </div>
    </article>
  );
}

/** Masaüstü 3, tablet 2, mobil 1 sütun. */
export function MarketGrid({ children }) {
  return <div className="row g-3 row-cols-1 row-cols-md-2 row-cols-xl-3">{children}</div>;
}

export function MarketGridSkeleton({ count = 3 }) {
  return (
    <MarketGrid>
      {Array.from({ length: count }).map((_, i) => (
        <div className="col" key={i} aria-hidden="true">
          <div className="cx-market">
            <div className="cx-cover cx-skel" style={{ borderRadius: 0 }} />
            <div className="cx-market-body">
              <div className="cx-skel" style={{ height: 18, width: '65%' }} />
              <div className="cx-skel" style={{ height: 12, width: '45%' }} />
              <div className="cx-skel" style={{ height: 12, width: '80%' }} />
            </div>
          </div>
        </div>
      ))}
    </MarketGrid>
  );
}

/* =====================================================================
   Bölüm başlığı, boş durum, hata
   ===================================================================== */
export function Section({ title, subtitle, action, children, id }) {
  return (
    <section className="cx-section" aria-labelledby={id}>
      <div className="cx-section-head">
        <div><h2 id={id}>{title}</h2>{subtitle && <p>{subtitle}</p>}</div>
        {action}
      </div>
      {children}
    </section>
  );
}

export function EmptyState({ icon: Icon = PackageSearch, title, children, action }) {
  return (
    <div className="cx-empty">
      <div className="cx-empty-icon"><Icon size={26} aria-hidden="true" /></div>
      <div className="fw-bold">{title}</div>
      {children && <div className="small text-muted mt-1">{children}</div>}
      {action && <div className="mt-3">{action}</div>}
    </div>
  );
}

export function ErrorState({ message, onRetry }) {
  return (
    <div className="cx-empty" role="alert" style={{ borderColor: '#F3C7C2' }}>
      <div className="cx-empty-icon" style={{ background: '#FDECEA', color: '#C0392B' }}><AlertTriangle size={24} aria-hidden="true" /></div>
      <div className="fw-bold">Bir sorun oluştu</div>
      <div className="small text-muted mt-1">{message}</div>
      {onRetry && <button className="btn btn-outline-secondary btn-sm mt-3" onClick={onRetry}><RefreshCw size={14} className="me-1" aria-hidden="true" />Tekrar dene</button>}
    </div>
  );
}

/* =====================================================================
   Kategoriler — veritabanındaki kategorilere anahtar kelimeyle eşlenir
   ===================================================================== */
const norm = (s) => (s ?? '').toLocaleLowerCase('tr-TR').replace(/ı/g, 'i').replace(/ş/g, 's').replace(/ğ/g, 'g').replace(/ü/g, 'u').replace(/ö/g, 'o').replace(/ç/g, 'c');
export const HOME_CATEGORIES = [
  { label: 'Temel Gıda', key: 'temel', Icon: Wheat, bg: '#FEF3DF', fg: '#B26A00' },
  { label: 'İçecekler', key: 'icecek', Icon: CupSoda, bg: '#E3F2FD', fg: '#1565C0' },
  { label: 'Atıştırmalık', key: 'atistirma', Icon: Cookie, bg: '#FBE9E7', fg: '#C2410C' },
  { label: 'Süt Ürünleri', key: 'sut', Icon: Milk, bg: '#EEF2FF', fg: '#4338CA' },
  { label: 'Meyve ve Sebze', key: 'meyve', Icon: Apple, bg: '#E7F5EE', fg: '#0F7F4F' },
  { label: 'Temizlik', key: 'temizlik', Icon: SprayCan, bg: '#E0F7FA', fg: '#00838F' },
  { label: 'Kişisel Bakım', key: 'kisisel', Icon: Sparkles, bg: '#FCE7F3', fg: '#BE185D' },
  { label: 'Evcil Hayvan', key: 'evcil', Icon: PawPrint, bg: '#F3E8FF', fg: '#7E22CE' }
];

export function useCategories() {
  const [cats, setCats] = useState(null);
  useEffect(() => { http.get('/shop/categories').then((r) => setCats(r.data)).catch(() => setCats([])); }, []);
  return cats;
}

export function CategoryRail() {
  const cats = useCategories();
  if (!cats) return <div className="cx-rail" aria-hidden="true">{HOME_CATEGORIES.map((c) => <div key={c.key} className="cx-cat cx-skel" style={{ height: 112 }} />)}</div>;
  const tiles = HOME_CATEGORIES.map((t) => ({ ...t, cat: cats.find((c) => norm(c.name).includes(t.key)) })).filter((t) => t.cat);
  if (tiles.length === 0) return null;
  return (
    <nav className="cx-rail" aria-label="Kategoriler">
      {tiles.map(({ label, Icon, bg, fg, cat }) => (
        <Link key={cat.id} className="cx-cat" to={`/ara?kategori=${cat.id}&ad=${encodeURIComponent(cat.name)}`}>
          <span className="cx-cat-icon" style={{ background: bg, color: fg }}><Icon size={24} aria-hidden="true" /></span>
          {label}
        </Link>
      ))}
    </nav>
  );
}
