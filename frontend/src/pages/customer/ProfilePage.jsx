import { useCallback, useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import http, { errorMessage } from '../../api/http';
import { useAuth } from '../../context/AuthContext';
import { useToast } from '../../context/ToastContext';
import { useConfirm } from '../../context/ConfirmContext';
import { Empty, ErrorBox, Modal, PageHeader, Spinner } from '../../components/ui';
import { passwordError, PasswordFields } from '../auth/AuthPages';

export const MAX_ADDRESSES = 5;
const TITLES = ['Ev', 'İş', 'Okul', 'Yazlık', 'Diğer'];
const Lbl = ({ t, children }) => <div className="mb-2"><label className="form-label small fw-semibold mb-1">{t}</label>{children}</div>;

/** Yalnızca uygulama içi yollar (açık yönlendirme yok). */
const safeReturn = (p) => (p && p.startsWith('/') && !p.startsWith('//') ? p : null);

export function Profile() {
  const [params, setParams] = useSearchParams();
  const returnTo = safeReturn(params.get('donus'));
  return (
    <>
      <PageHeader title="Profilim" />
      <div className="row g-3">
        <div className="col-lg-5">
          <AccountCard />
          <EmailCard />
          <PasswordCard />
        </div>
        <div className="col-lg-7">
          <AddressesCard openNew={params.get('yeniAdres') === '1'} returnTo={returnTo} onConsumed={() => setParams({}, { replace: true })} />
        </div>
      </div>
    </>
  );
}

/* ---------------- Hesap bilgileri ---------------- */
function AccountCard() {
  const toast = useToast();
  const { reloadUser } = useAuth();
  const [p, setP] = useState(null);
  const [f, setF] = useState({ fullName: '', phone: '' });
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    http.get('/me/profile').then((r) => { setP(r.data); setF({ fullName: r.data.fullName, phone: r.data.phone ?? '' }); }).catch((e) => setErr(errorMessage(e)));
  }, []);
  const save = async (e) => {
    e.preventDefault();
    if (f.fullName.trim().length < 2) return setErr('Ad soyad en az 2 karakter olmalıdır.');
    const d = f.phone.replace(/\D/g, '');
    if (f.phone.trim() && (d.length < 10 || d.length > 12)) return setErr('Geçerli bir telefon numarası girin (ör. 05xx xxx xx xx).');
    setErr(''); setBusy(true);
    try {
      const { data } = await http.put('/me/profile', { fullName: f.fullName.trim(), phone: f.phone.trim() || null });
      setP(data); await reloadUser(); toast.success('Bilgileriniz güncellendi.');
    } catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
  };
  if (!p) return <div className="card mb-3"><div className="card-body">{err ? <ErrorBox message={err} /> : <Spinner />}</div></div>;
  return (
    <form className="card mb-3" onSubmit={save}><div className="card-body">
      <h6>Hesap bilgileri</h6>
      <ErrorBox message={err} />
      <Lbl t="Ad soyad"><input className="form-control" maxLength={150} value={f.fullName} onChange={(e) => setF({ ...f, fullName: e.target.value })} /></Lbl>
      <Lbl t="E-posta"><input className="form-control" value={p.email} disabled /></Lbl>
      <Lbl t="Telefon (eve teslimatta kurye bu numarayı arar)">
        <input className="form-control" inputMode="tel" maxLength={20} placeholder="05xx xxx xx xx" value={f.phone} onChange={(e) => setF({ ...f, phone: e.target.value })} />
      </Lbl>
      <button className="btn btn-mg btn-sm" disabled={busy}>{busy ? 'Kaydediliyor...' : 'Kaydet'}</button>
    </div></form>
  );
}

/* ---------------- E-posta değiştirme (yeni adrese kod) ---------------- */
function EmailCard() {
  const toast = useToast();
  const { applyAuth } = useAuth();
  const [step, setStep] = useState(0); // 0 kapalı, 1 bilgi, 2 kod
  const [f, setF] = useState({ newEmail: '', currentPassword: '', code: '' });
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const reset = () => { setStep(0); setF({ newEmail: '', currentPassword: '', code: '' }); setErr(''); };
  const sendCode = async (e) => {
    e.preventDefault(); setErr(''); setBusy(true);
    try { await http.post('/auth/change-email/send-code', { newEmail: f.newEmail.trim(), currentPassword: f.currentPassword }); setStep(2); toast.success('Doğrulama kodu yeni adresinize gönderildi.'); }
    catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
  };
  const confirm = async (e) => {
    e.preventDefault(); setErr(''); setBusy(true);
    try {
      const { data } = await http.post('/auth/change-email/confirm', { newEmail: f.newEmail.trim(), code: f.code.trim() });
      applyAuth(data); reset(); toast.success('E-posta adresiniz değiştirildi. Diğer cihazlardaki oturumlarınız kapatıldı.');
      window.location.reload(); // profil kartı yeni adresi göstersin
    } catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
  };
  return (
    <div className="card mb-3"><div className="card-body">
      <div className="d-flex justify-content-between align-items-center"><h6 className="mb-0">E-posta değiştir</h6>
        {step === 0 && <button className="btn btn-outline-secondary btn-sm" onClick={() => setStep(1)}>Değiştir</button>}</div>
      {step > 0 && <div className="mt-2"><ErrorBox message={err} /></div>}
      {step === 1 && (
        <form onSubmit={sendCode}>
          <Lbl t="Yeni e-posta"><input type="email" required className="form-control" maxLength={200} value={f.newEmail} onChange={(e) => setF({ ...f, newEmail: e.target.value })} /></Lbl>
          <Lbl t="Mevcut şifreniz (güvenlik için)"><input type="password" required className="form-control" autoComplete="current-password" value={f.currentPassword} onChange={(e) => setF({ ...f, currentPassword: e.target.value })} /></Lbl>
          <div className="d-flex gap-2"><button className="btn btn-mg btn-sm" disabled={busy}>Kod gönder</button><button type="button" className="btn btn-link btn-sm" onClick={reset}>Vazgeç</button></div>
        </form>
      )}
      {step === 2 && (
        <form onSubmit={confirm}>
          <div className="small mb-2"><strong>{f.newEmail}</strong> adresine gönderilen 6 haneli kodu girin (10 dk geçerli).</div>
          <Lbl t="Doğrulama kodu"><input required inputMode="numeric" maxLength={6} className="form-control" value={f.code} onChange={(e) => setF({ ...f, code: e.target.value.replace(/\D/g, '') })} /></Lbl>
          <div className="d-flex gap-2"><button className="btn btn-mg btn-sm" disabled={busy || f.code.length !== 6}>Onayla</button><button type="button" className="btn btn-link btn-sm" onClick={reset}>Vazgeç</button></div>
        </form>
      )}
    </div></div>
  );
}

/* ---------------- Şifre değiştirme ---------------- */
function PasswordCard() {
  const toast = useToast();
  const { applyAuth } = useAuth();
  const [open, setOpen] = useState(false);
  const [f, setF] = useState({ currentPassword: '', newPassword: '', confirmPassword: '' });
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const save = async (e) => {
    e.preventDefault();
    const pe = passwordError(f.newPassword, f.confirmPassword);
    if (pe) return setErr(pe);
    setErr(''); setBusy(true);
    try {
      const { data } = await http.post('/auth/change-password', f);
      applyAuth(data); setOpen(false); setF({ currentPassword: '', newPassword: '', confirmPassword: '' });
      toast.success('Şifreniz değiştirildi. Diğer cihazlardaki oturumlarınız kapatıldı.');
    } catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
  };
  return (
    <div className="card mb-3"><div className="card-body">
      <div className="d-flex justify-content-between align-items-center"><h6 className="mb-0">Şifre değiştir</h6>
        {!open && <button className="btn btn-outline-secondary btn-sm" onClick={() => setOpen(true)}>Değiştir</button>}</div>
      {open && (
        <form className="mt-2" onSubmit={save}>
          <ErrorBox message={err} />
          <Lbl t="Mevcut şifre"><input type="password" required className="form-control" autoComplete="current-password" value={f.currentPassword} onChange={(e) => setF({ ...f, currentPassword: e.target.value })} /></Lbl>
          <PasswordFields password={f.newPassword} confirm={f.confirmPassword}
            onPassword={(e) => setF({ ...f, newPassword: e.target.value })} onConfirm={(e) => setF({ ...f, confirmPassword: e.target.value })} />
          <div className="d-flex gap-2"><button className="btn btn-mg btn-sm" disabled={busy}>{busy ? 'Kaydediliyor...' : 'Şifreyi değiştir'}</button>
            <button type="button" className="btn btn-link btn-sm" onClick={() => { setOpen(false); setErr(''); }}>Vazgeç</button></div>
        </form>
      )}
    </div></div>
  );
}

/* ---------------- Adresler ---------------- */
function AddressesCard({ openNew, returnTo, onConsumed }) {
  const toast = useToast();
  const confirm = useConfirm();
  const nav = useNavigate();
  const [list, setList] = useState(null);
  const [err, setErr] = useState('');
  const [form, setForm] = useState(null); // null | {} yeni | adres (düzenle)
  const [ret, setRet] = useState(returnTo);
  const load = useCallback(() => http.get('/me/addresses').then((r) => setList(r.data)).catch((e) => setErr(errorMessage(e))), []);
  useEffect(() => { load(); }, [load]);
  // Sepetten "Adres Ekle" ile gelindiyse formu aç
  useEffect(() => {
    if (!openNew || !list) return;
    if (list.length < MAX_ADDRESSES) setForm({});
    setRet(returnTo);
    onConsumed();
  }, [openNew, list]); // eslint-disable-line

  const full = list && list.length >= MAX_ADDRESSES;
  const del = async (a) => {
    if (!(await confirm({ title: 'Adresi sil', message: `"${a.title}" adresi silinsin mi? Geçmiş siparişlerinizin adresi değişmez.`, confirmText: 'Sil' }))) return;
    try { await http.delete(`/me/addresses/${a.id}`); toast.success('Adres silindi.'); load(); } catch (e) { toast.error(errorMessage(e)); }
  };
  const makeDefault = async (a) => {
    try { await http.post(`/me/addresses/${a.id}/default`); toast.success(`"${a.title}" varsayılan adres yapıldı.`); load(); } catch (e) { toast.error(errorMessage(e)); }
  };
  const saved = (addr, isNew, goBack) => {
    setForm(null);
    toast.success(isNew ? 'Adres kaydedildi.' : 'Adres güncellendi.');
    if (isNew && goBack && ret) return nav(`${ret}?adres=${addr.id}`);
    load();
  };

  useEffect(() => {
    if (window.location.hash === '#adresler') document.getElementById('adresler')?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }, []);
  return (
    <div className="card" id="adresler" style={{ scrollMarginTop: 90 }}><div className="card-body">
      <div className="d-flex justify-content-between align-items-center mb-2">
        <h6 className="mb-0">Adreslerim <span className="text-muted small">({list?.length ?? 0}/{MAX_ADDRESSES})</span></h6>
        <button className="btn btn-mg btn-sm" disabled={!list || full} onClick={() => setForm({})}>+ Yeni adres</button>
      </div>
      {full && <div className="alert alert-warning small py-2">En fazla {MAX_ADDRESSES} adres kaydedebilirsiniz. Yeni adres eklemek için mevcut adreslerinizden birini silin.</div>}
      {ret && !form && <div className="alert alert-info small py-2 d-flex justify-content-between align-items-center">
        <span>Sepetteki ürünleriniz korunuyor.</span><button className="btn btn-sm btn-outline-primary" onClick={() => nav(ret)}>Sepete dön</button></div>}
      <ErrorBox message={err} />
      {!list ? <Spinner /> : list.length === 0 ? (
        <Empty icon="📍" title="Kayıtlı adresiniz yok">Eve teslimat siparişi verebilmek için bir adres ekleyin.</Empty>
      ) : list.map((a) => (
        <div key={a.id} className={`border rounded p-2 mb-2 ${a.isDefault ? 'border-success' : ''}`}>
          <div className="d-flex justify-content-between">
            <div><strong>{a.title}</strong>{a.isDefault && <span className="badge text-bg-success ms-2">Varsayılan</span>}
              {a.latitude != null && <span className="badge text-bg-light border ms-1" title="Konum kayıtlı">📍 konumlu</span>}</div>
            <div className="d-flex gap-1">
              {!a.isDefault && <button className="btn btn-link btn-sm p-0 me-2" onClick={() => makeDefault(a)}>Varsayılan yap</button>}
              <button className="btn btn-outline-secondary btn-sm" onClick={() => setForm(a)}>Düzenle</button>
              <button className="btn btn-outline-danger btn-sm" onClick={() => del(a)}>Sil</button>
            </div>
          </div>
          <div className="small">{a.fullText}</div>
          <div className="small text-muted">{a.district} / {a.city}</div>
        </div>
      ))}
      {form && <AddressFormModal a={form.id ? form : null} returnTo={ret} onClose={() => setForm(null)} onSaved={saved} />}
    </div></div>
  );
}

const emptyAddr = { title: 'Ev', city: '', district: '', neighborhood: '', street: '', buildingNo: '', apartmentNo: '', floor: '', directions: '', latitude: null, longitude: null, isDefault: false };

/** Adres ekleme/düzenleme. "Mevcut Konumumu Kullan" konumdan il/ilçe/mahalle/sokağı doldurur; kullanıcı kontrol edip tamamlar. */
export function AddressFormModal({ a, returnTo, onClose, onSaved }) {
  const isNew = !a;
  const [f, setF] = useState(() => (isNew ? emptyAddr : { ...emptyAddr, ...a, floor: a.floor ?? '', directions: a.directions ?? '' }));
  const [customTitle, setCustomTitle] = useState(!isNew && !TITLES.includes(a.title));
  const [goBack, setGoBack] = useState(!!returnTo);
  const [err, setErr] = useState('');
  const [geo, setGeo] = useState({ busy: false, msg: '', filled: false });
  const [busy, setBusy] = useState(false);
  const set = (k) => (e) => setF((s) => ({ ...s, [k]: e.target.value }));

  const fillFromLocation = () => {
    if (!window.isSecureContext) return setGeo({ busy: false, msg: 'Konum özelliği yalnızca HTTPS veya localhost üzerinde çalışır. Adresi elle girebilirsiniz.', filled: false });
    if (!navigator.geolocation) return setGeo({ busy: false, msg: 'Tarayıcınız konum özelliğini desteklemiyor. Adresi elle girebilirsiniz.', filled: false });
    setGeo({ busy: true, msg: 'Konumunuz alınıyor...', filled: false });
    navigator.geolocation.getCurrentPosition(async (pos) => {
      const lat = +pos.coords.latitude.toFixed(6);
      const lng = +pos.coords.longitude.toFixed(6);
      setF((s) => ({ ...s, latitude: lat, longitude: lng }));
      try {
        const { data } = await http.get('/geo/reverse', { params: { lat, lng } });
        setF((s) => ({
          ...s,
          city: data.city ?? s.city, district: data.district ?? s.district, neighborhood: data.neighborhood ?? s.neighborhood,
          street: data.street ?? s.street, buildingNo: data.buildingNo ?? s.buildingNo
        }));
        setGeo({ busy: false, filled: true, msg: `Konumdan bulunan adres: ${data.displayName ?? ''}` });
      } catch (e) {
        setGeo({ busy: false, filled: false, msg: `Konum kaydedildi ancak adres bilgisi getirilemedi (${errorMessage(e)}). Lütfen adres alanlarını elle doldurun.` });
      }
    }, (e) => {
      setGeo({ busy: false, filled: false, msg: e.code === 1 ? 'Konum izni verilmedi. Adresinizi elle girebilirsiniz.' : 'Konum alınamadı. Adresinizi elle girebilirsiniz.' });
    }, { enableHighAccuracy: true, timeout: 15000, maximumAge: 60000 });
  };

  const validate = () => {
    if (f.title.trim().length < 2) return 'Adres başlığı en az 2 karakter olmalıdır.';
    const req = [['city', 'İl'], ['district', 'İlçe'], ['neighborhood', 'Mahalle'], ['street', 'Cadde / sokak'], ['buildingNo', 'Bina no'], ['apartmentNo', 'Daire no']];
    const missing = req.filter(([k]) => !String(f[k] ?? '').trim()).map(([, l]) => l);
    return missing.length ? `Eksik alanlar: ${missing.join(', ')}.` : null;
  };
  const save = async () => {
    const v = validate();
    if (v) return setErr(v);
    setErr(''); setBusy(true);
    const body = { ...f, floor: f.floor.trim() || null, directions: f.directions.trim() || null };
    try {
      const { data } = isNew ? await http.post('/me/addresses', body) : await http.put(`/me/addresses/${a.id}`, body);
      onSaved(data, isNew, goBack);
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };

  return (
    <Modal title={isNew ? 'Yeni adres' : `Adresi düzenle: ${a.title}`} onClose={onClose}
      footer={<button className="btn btn-mg" disabled={busy || geo.busy} onClick={save}>{busy ? 'Kaydediliyor...' : 'Adresi kaydet'}</button>}>
      <ErrorBox message={err} />
      <Lbl t="Adres başlığı">
        <div className="d-flex flex-wrap gap-1 mb-1">
          {TITLES.map((t) => <button type="button" key={t} className={`btn btn-sm ${!customTitle && f.title === t ? 'btn-mg' : 'btn-outline-secondary'}`}
            onClick={() => { setCustomTitle(false); setF((s) => ({ ...s, title: t })); }}>{t}</button>)}
          <button type="button" className={`btn btn-sm ${customTitle ? 'btn-mg' : 'btn-outline-secondary'}`} onClick={() => { setCustomTitle(true); setF((s) => ({ ...s, title: '' })); }}>Özel ad</button>
        </div>
        {customTitle && <input className="form-control form-control-sm" maxLength={30} placeholder="ör. Annemin evi" value={f.title} onChange={set('title')} />}
      </Lbl>

      <button type="button" className="btn btn-outline-primary btn-sm mb-2" disabled={geo.busy} onClick={fillFromLocation}>
        📍 {geo.busy ? 'Konum alınıyor...' : 'Mevcut Konumumu Kullan'}
      </button>
      {geo.msg && <div className={`alert ${geo.filled ? 'alert-warning' : 'alert-secondary'} small py-2`}>
        {geo.msg}{geo.filled && <div className="fw-semibold mt-1">Lütfen otomatik doldurulan bilgileri kontrol edin; bina, daire ve kat bilgilerini tamamlayın.</div>}
      </div>}

      <div className="row g-2">
        <div className="col-6"><Lbl t="İl *"><input className="form-control" maxLength={80} value={f.city} onChange={set('city')} /></Lbl></div>
        <div className="col-6"><Lbl t="İlçe *"><input className="form-control" maxLength={80} value={f.district} onChange={set('district')} /></Lbl></div>
        <div className="col-12"><Lbl t="Mahalle *"><input className="form-control" maxLength={100} value={f.neighborhood} onChange={set('neighborhood')} /></Lbl></div>
        <div className="col-12"><Lbl t="Cadde / Sokak *"><input className="form-control" maxLength={150} value={f.street} onChange={set('street')} /></Lbl></div>
        <div className="col-4"><Lbl t="Bina no *"><input className="form-control" maxLength={10} value={f.buildingNo} onChange={set('buildingNo')} /></Lbl></div>
        <div className="col-4"><Lbl t="Kat"><input className="form-control" maxLength={10} value={f.floor} onChange={set('floor')} /></Lbl></div>
        <div className="col-4"><Lbl t="Daire no *"><input className="form-control" maxLength={10} value={f.apartmentNo} onChange={set('apartmentNo')} /></Lbl></div>
        <div className="col-12"><Lbl t="Açık adres / adres tarifi"><textarea className="form-control" rows={2} maxLength={300} placeholder="ör. Eczanenin yanındaki apartman, yeşil kapı"
          value={f.directions} onChange={set('directions')} /></Lbl></div>
      </div>
      {f.latitude != null && <div className="small text-muted mb-2">Konum: {f.latitude}, {f.longitude}{' '}
        <button type="button" className="btn btn-link btn-sm p-0" onClick={() => setF((s) => ({ ...s, latitude: null, longitude: null }))}>konumu kaldır</button></div>}
      {(isNew || !a.isDefault) && <div className="form-check"><input id="adr-def" type="checkbox" className="form-check-input" checked={f.isDefault}
        onChange={(e) => setF((s) => ({ ...s, isDefault: e.target.checked }))} /><label htmlFor="adr-def" className="form-check-label">Varsayılan adresim olsun</label></div>}
      {isNew && returnTo && <div className="form-check"><input id="adr-back" type="checkbox" className="form-check-input" checked={goBack}
        onChange={(e) => setGoBack(e.target.checked)} /><label htmlFor="adr-back" className="form-check-label">Kaydettikten sonra sepete dön</label></div>}
    </Modal>
  );
}
