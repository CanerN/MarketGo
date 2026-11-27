import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, NavLink, Outlet, useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import {
  Bell, ChevronDown, Heart, Home, LayoutDashboard, LocateFixed, LogIn, LogOut, MapPin, Receipt, Search, ShoppingBag, ShoppingCart,
  Store, User, UserRound, X
} from 'lucide-react';
import http from '../api/http';
import { useAuth } from '../context/AuthContext';
import { useCart } from '../context/CartContext';
import { useLocationPref } from '../context/LocationContext';
import { Spinner } from '../components/ui';
import { dateTime } from '../utils';

const Brand = ({ compact = false }) => (
  <Link to="/" className="brand" aria-label="MarketGo ana sayfa">
    <span className="brand-mark"><ShoppingBag size={18} aria-hidden="true" /></span>
    {!compact && <span className="d-none d-sm-inline" style={{ color: 'var(--mg-dark)' }}>Market<span>Go</span></span>}
  </Link>
);

/** Dışarı tıklanınca / Escape ile kapanan açılır menü durumu. */
function useDropdown() {
  const [open, setOpen] = useState(false);
  const ref = useRef(null);
  useEffect(() => {
    if (!open) return undefined;
    const onDown = (e) => { if (ref.current && !ref.current.contains(e.target)) setOpen(false); };
    const onKey = (e) => { if (e.key === 'Escape') setOpen(false); };
    document.addEventListener('mousedown', onDown);
    document.addEventListener('keydown', onKey);
    return () => { document.removeEventListener('mousedown', onDown); document.removeEventListener('keydown', onKey); };
  }, [open]);
  return { open, setOpen, ref };
}

/** Uygulama içi bildirimler (sipariş durumu, ödeme, iade). 30 sn'de bir yenilenir. Panelde koyu tema ile de kullanılır. */
export function NotificationBell({ dark = false }) {
  const [data, setData] = useState({ unreadCount: 0, items: [] });
  const { open, setOpen, ref } = useDropdown();
  const nav = useNavigate();
  const load = useCallback(() => http.get('/me/notifications').then((r) => setData(r.data)).catch(() => {}), []);
  useEffect(() => { load(); const t = setInterval(load, 30000); return () => clearInterval(t); }, [load]);
  const toggle = async () => {
    const next = !open;
    setOpen(next);
    if (next && data.unreadCount > 0) {
      try { await http.post('/me/notifications/read-all'); } catch { /* yoksay */ }
      setData((d) => ({ ...d, unreadCount: 0 }));
    }
  };
  return (
    <div className="position-relative" ref={ref}>
      <button className={dark ? 'btn btn-sm btn-outline-light position-relative' : 'cx-icon-btn'} onClick={toggle}
        aria-label={`Bildirimler${data.unreadCount ? `, ${data.unreadCount} okunmamış` : ''}`} aria-expanded={open} aria-haspopup="true">
        <Bell size={dark ? 16 : 20} aria-hidden="true" />
        {data.unreadCount > 0 && <span className={dark ? 'badge bg-danger ms-1' : 'cx-count'}>{data.unreadCount}</span>}
      </button>
      {open && (
        <div className="cx-menu text-body" style={{ width: 'min(360px, 92vw)', maxHeight: 440, overflowY: 'auto', ...(dark ? { left: 0, right: 'auto' } : {}) }}>
          <div className="cx-menu-head fw-bold">Bildirimler</div>
          {data.items.length === 0 ? <div className="p-3 small text-muted">Bildiriminiz yok.</div> : data.items.map((n) => (
            <button key={n.id} type="button" className="cx-menu-item d-block" style={n.isRead ? undefined : { background: 'var(--mg-soft)' }}
              onClick={() => { setOpen(false); if (n.orderId) nav(dark ? '/panel/siparisler' : '/siparislerim'); }}>
              <div className="small fw-bold">{n.title}</div>
              <div className="small">{n.message}</div>
              <div className="small text-muted">{dateTime(n.createdAt)}</div>
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

/** Konum seçici: mevcut konum veya konumu kayıtlı bir adres. Marketlerin mesafeye göre sıralanmasında kullanılır. */
function LocationPicker({ compact = false }) {
  const { user } = useAuth();
  const { location, setLocation, useCurrent } = useLocationPref();
  const { open, setOpen, ref } = useDropdown();
  const [addresses, setAddresses] = useState(null);
  const [msg, setMsg] = useState('');
  const [busy, setBusy] = useState(false);
  const isCustomer = !!user?.roles.includes('Customer');
  useEffect(() => {
    if (open && isCustomer && addresses === null) http.get('/me/addresses').then((r) => setAddresses(r.data)).catch(() => setAddresses([]));
  }, [open, isCustomer, addresses]);
  const current = async () => { setBusy(true); setMsg(''); const err = await useCurrent(); setBusy(false); if (err) setMsg(`${err} Adresinizi seçebilir veya arama yapabilirsiniz.`); else setOpen(false); };
  return (
    <div className="position-relative" ref={ref}>
      <button type="button" className="cx-loc-btn" onClick={() => setOpen(!open)} aria-expanded={open} aria-haspopup="true"
        aria-label={`Konum: ${location?.label ?? 'seçilmedi'}`} style={compact ? { maxWidth: 170 } : undefined}>
        <MapPin size={18} style={{ color: 'var(--mg)', flexShrink: 0 }} aria-hidden="true" />
        <span className="cx-loc-text"><small>Konum</small>{location?.label ?? 'Konum seç'}</span>
        <ChevronDown size={16} aria-hidden="true" />
      </button>
      {open && (
        <div className="cx-menu" style={{ left: 0, right: 'auto', width: 'min(320px, 92vw)' }}>
          <div className="cx-menu-head"><div className="fw-bold">Konumunu seç</div><div className="small text-muted">Yakındaki marketleri sıralamak için kullanılır.</div></div>
          <button type="button" className="cx-menu-item" onClick={current} disabled={busy}><LocateFixed size={18} aria-hidden="true" />{busy ? 'Konum alınıyor...' : 'Mevcut konumumu kullan'}</button>
          {msg && <div className="small text-danger px-2 pb-2">{msg}</div>}
          {isCustomer && (addresses === null ? <div className="p-2"><Spinner text="Adresler..." /></div> : addresses.map((a) => (
            <button type="button" key={a.id} className="cx-menu-item" disabled={a.latitude == null}
              title={a.latitude == null ? 'Bu adresin konumu kayıtlı değil. Profilinizden "Mevcut Konumumu Kullan" ile ekleyebilirsiniz.' : undefined}
              onClick={() => { setLocation({ label: `${a.title} · ${a.district}`, lat: Number(a.latitude), lng: Number(a.longitude), source: 'address', addressId: a.id }); setOpen(false); }}>
              <MapPin size={18} aria-hidden="true" />
              <span><span className="d-block fw-semibold">{a.title}</span><span className="small text-muted">{a.district} / {a.city}{a.latitude == null && ' · konum yok'}</span></span>
            </button>
          )))}
          {isCustomer && <Link to="/profilim" className="cx-menu-item small" onClick={() => setOpen(false)}>Adreslerimi yönet</Link>}
          {location && <button type="button" className="cx-menu-item small" onClick={() => { setLocation(null); setOpen(false); }}><X size={16} aria-hidden="true" />Konumu temizle</button>}
        </div>
      )}
    </div>
  );
}

function SearchBar({ className = '' }) {
  const nav = useNavigate();
  const loc = useLocation();
  const [params] = useSearchParams();
  const [q, setQ] = useState('');
  useEffect(() => { if (loc.pathname === '/ara') setQ(params.get('q') ?? ''); }, [loc.pathname, params]);
  const submit = (e) => { e.preventDefault(); const v = q.trim(); if (v) nav(`/ara?q=${encodeURIComponent(v)}`); };
  return (
    <form role="search" className={`cx-search ${className}`} onSubmit={submit}>
      <Search size={18} className="cx-search-icon" aria-hidden="true" />
      <input type="search" className="form-control" placeholder="Ürün veya market ara..." aria-label="Ürün veya market ara" value={q} onChange={(e) => setQ(e.target.value)} />
    </form>
  );
}

function UserMenu() {
  const { user, logout } = useAuth();
  const nav = useNavigate();
  const { open, setOpen, ref } = useDropdown();
  const initials = (user.fullName ?? '?').split(' ').filter(Boolean).slice(0, 2).map((p) => p[0]).join('').toLocaleUpperCase('tr-TR');
  const isCustomer = user.roles.includes('Customer');
  const panel = user.roles.includes('Admin') ? '/admin' : user.roles.includes('MarketOwner') ? '/panel' : null;
  const go = (to) => { setOpen(false); nav(to); };
  return (
    <div className="position-relative" ref={ref}>
      <button type="button" className="cx-avatar-btn" onClick={() => setOpen(!open)} aria-expanded={open} aria-haspopup="true" aria-label="Kullanıcı menüsü">
        <span className="cx-avatar" aria-hidden="true">{initials}</span><ChevronDown size={16} className="d-none d-md-inline" aria-hidden="true" />
      </button>
      {open && (
        <div className="cx-menu" role="menu">
          <div className="cx-menu-head"><div className="fw-bold text-truncate">{user.fullName}</div><div className="small text-muted text-truncate">{user.email}</div></div>
          {isCustomer && <>
            <button role="menuitem" className="cx-menu-item" onClick={() => go('/profilim')}><UserRound size={18} aria-hidden="true" />Profilim</button>
            <button role="menuitem" className="cx-menu-item" onClick={() => go('/profilim#adresler')}><MapPin size={18} aria-hidden="true" />Adreslerim</button>
            <button role="menuitem" className="cx-menu-item" onClick={() => go('/siparislerim')}><Receipt size={18} aria-hidden="true" />Siparişlerim</button>
            <button role="menuitem" className="cx-menu-item" onClick={() => go('/favorilerim')}><Heart size={18} aria-hidden="true" />Favorilerim</button>
          </>}
          {panel && <button role="menuitem" className="cx-menu-item" onClick={() => go(panel)}><LayoutDashboard size={18} aria-hidden="true" />Panele git</button>}
          <button role="menuitem" className="cx-menu-item danger" onClick={async () => { setOpen(false); await logout(); nav('/'); }}><LogOut size={18} aria-hidden="true" />Çıkış Yap</button>
        </div>
      )}
    </div>
  );
}

const SIDE_LINKS = [
  { to: '/', end: true, label: 'Ana Sayfa', Icon: Home },
  { to: '/marketler', label: 'Marketler', Icon: Store },
  { to: '/favorilerim', label: 'Favorilerim', Icon: Heart, customer: true },
  { to: '/siparislerim', label: 'Siparişlerim', Icon: Receipt, customer: true },
  { to: '/profilim', label: 'Profilim', Icon: User, customer: true }
];

export function CustomerLayout() {
  const { user } = useAuth();
  const { count } = useCart();
  const loc = useLocation();
  const isCustomer = !!user?.roles.includes('Customer');
  useEffect(() => { window.scrollTo(0, 0); }, [loc.pathname]);
  return (
    <>
      <a href="#icerik" className="cx-skip">İçeriğe geç</a>
      <header className="cx-nav">
        <div className="cx-nav-inner">
          <Brand />
          <div className="d-none d-md-block"><LocationPicker /></div>
          <SearchBar className="d-none d-md-block mx-lg-3" />
          <div className="ms-auto d-flex align-items-center gap-1">
            {isCustomer && <NotificationBell />}
            {isCustomer && <Link to="/favorilerim" className="cx-icon-btn d-none d-md-inline-flex" aria-label="Favorilerim"><Heart size={20} aria-hidden="true" /></Link>}
            <Link to="/sepet" className="cx-icon-btn" aria-label={`Sepet${count ? `, ${count} ürün` : ''}`}>
              <ShoppingCart size={20} aria-hidden="true" />{count > 0 && <span className="cx-count">{count}</span>}
            </Link>
            {user ? <UserMenu /> : (
              <>
                <Link to="/giris" state={{ from: loc.pathname }} className="btn btn-mg btn-sm ms-1"><LogIn size={16} className="me-1" aria-hidden="true" />Giriş</Link>
                <Link to="/kayit" className="btn btn-outline-secondary btn-sm d-none d-sm-inline-block">Kayıt ol</Link>
              </>
            )}
          </div>
        </div>
        {/* Mobil: konum + geniş arama ikinci satırda */}
        <div className="cx-mobile-search d-md-none d-flex gap-2 align-items-center">
          <LocationPicker compact />
          <SearchBar />
        </div>
      </header>

      <div className="cx-shell">
        <aside className="cx-side d-none d-lg-block" aria-label="Ana menü">
          <nav>
            {SIDE_LINKS.filter((l) => !l.customer || isCustomer).map(({ to, end, label, Icon }) => (
              <NavLink key={to} to={to} end={end} className={({ isActive }) => `cx-side-link ${isActive ? 'active' : ''}`}>
                <Icon size={20} aria-hidden="true" />{label}
              </NavLink>
            ))}
          </nav>
          {!user && (
            <div className="cx-side-card">
              <div className="fw-bold mb-1">Hesabın yok mu?</div>
              <div className="text-muted mb-2">Favorilerini kaydet, siparişlerini takip et.</div>
              <Link to="/kayit" className="btn btn-mg btn-sm w-100">Ücretsiz kayıt ol</Link>
            </div>
          )}
        </aside>
        <main id="icerik" className="cx-main" tabIndex={-1}>
          <Outlet />
        </main>
      </div>

      <nav className="cx-bottom d-lg-none" aria-label="Alt menü">
        <NavLink to="/" end className={({ isActive }) => (isActive ? 'active' : '')}><Home size={22} aria-hidden="true" />Ana Sayfa</NavLink>
        <NavLink to="/marketler" className={({ isActive }) => (isActive ? 'active' : '')}><Store size={22} aria-hidden="true" />Marketler</NavLink>
        <NavLink to="/sepet" className={({ isActive }) => (isActive ? 'active' : '')}><ShoppingCart size={22} aria-hidden="true" />Sepet{count > 0 && <span className="cx-count">{count}</span>}</NavLink>
        <NavLink to={isCustomer ? '/siparislerim' : '/giris'} className={({ isActive }) => (isActive ? 'active' : '')}><Receipt size={22} aria-hidden="true" />Siparişler</NavLink>
        <NavLink to={user ? (isCustomer ? '/profilim' : '/') : '/giris'} className={({ isActive }) => (isActive && user ? 'active' : '')}><User size={22} aria-hidden="true" />{user ? 'Hesabım' : 'Giriş'}</NavLink>
      </nav>
    </>
  );
}

const SideLink = ({ to, end, children }) => (
  <NavLink to={to} end={end} className={({ isActive }) => `nav-link ${isActive ? 'active' : ''}`}>{children}</NavLink>
);

function Shell({ title, links, children, bell }) {
  const { user, logout } = useAuth();
  const nav = useNavigate();
  return (
    <div className="d-flex layout-panel">
      <aside className="sidebar p-3 d-flex flex-column">
        <div className="mb-3 d-flex justify-content-between align-items-start">
          <div><span className="brand text-white">Market<span>Go</span></span><div className="small text-secondary">{title}</div></div>
          {bell && <NotificationBell dark />}
        </div>
        <ul className="nav flex-column gap-1">{links.map((l) => <li key={l.to}><SideLink to={l.to} end={l.end}>{l.label}</SideLink></li>)}</ul>
        <div className="mt-auto pt-3 small">
          <div className="text-truncate">{user?.fullName}</div>
          <button className="btn btn-sm btn-outline-light mt-2" onClick={async () => { await logout(); nav('/giris'); }}>Çıkış yap</button>
        </div>
      </aside>
      <div className="panel-main">{children}</div>
    </div>
  );
}

export function PanelLayout() {
  const { user, reloadUser } = useAuth();
  useEffect(() => { reloadUser().catch(() => {}); /* onay durumu güncel olsun */ }, []); // eslint-disable-line
  if (!user) return <Spinner />;
  const approved = user.marketStatus === 'Approved';
  return (
    <Shell title="Market Paneli" bell={approved} links={[
      { to: '/panel', end: true, label: '📊 Dashboard' },
      { to: '/panel/urunler', label: '📦 Ürünler' },
      { to: '/panel/stok', label: '🏷️ Stok' },
      { to: '/panel/satis', label: '🧾 Satış (POS)' },
      { to: '/panel/siparisler', label: '🛍️ Siparişler' },
      { to: '/panel/ayarlar', label: '⚙️ Market ayarları' },
      { to: '/panel/yorumlar', label: '⭐ Yorumlar' },
      { to: '/panel/alis', label: '🚚 Alış yap' },
      { to: '/panel/faturalar', label: '🧾 Faturalar' },
      { to: '/panel/cari', label: '📒 Cari hesaplar' }
    ]}>
      {approved ? <Outlet /> : (
        <div className="card mx-auto" style={{ maxWidth: 560 }}>
          <div className="card-body text-center py-5">
            <div style={{ fontSize: '3rem' }}>{user.marketStatus === 'Pending' ? '⏳' : '⛔'}</div>
            <h5 className="mt-2">
              {user.marketStatus === 'Pending' && 'Başvurunuz inceleniyor'}
              {user.marketStatus === 'Rejected' && 'Başvurunuz reddedildi'}
              {user.marketStatus === 'Suspended' && 'Marketiniz askıya alındı'}
            </h5>
            <p className="text-muted mb-3">
              {user.marketStatus === 'Pending' ? 'Sistem yöneticisi başvurunuzu onayladığında panele erişebileceksiniz.' : 'Ayrıntı için sistem yöneticisiyle iletişime geçin.'}
            </p>
            <button className="btn btn-outline-success" onClick={() => reloadUser()}>Durumu yenile</button>
          </div>
        </div>
      )}
    </Shell>
  );
}

export function AdminLayout() {
  return (
    <Shell title="Yönetici Paneli" links={[
      { to: '/admin', end: true, label: '🏪 Market başvuruları' },
      { to: '/admin/kategoriler', label: '🗂️ Kategoriler' },
      { to: '/admin/iadeler', label: '💳 İadeler' },
      { to: '/admin/yorumlar', label: '⭐ Yorumlar' }
    ]}>
      <Outlet />
    </Shell>
  );
}
