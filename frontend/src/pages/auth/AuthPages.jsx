import { Children, cloneElement, isValidElement, useEffect, useId, useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import http, { errorMessage } from '../../api/http';
import { homePathFor, useAuth } from '../../context/AuthContext';
import { ErrorBox } from '../../components/ui';

function AuthCard({ title, children }) {
  return (
    <div className="container py-5" style={{ maxWidth: 520 }}>
      <div className="text-center mb-3"><Link to="/" className="brand" style={{ fontSize: '2rem' }}>Market<span>Go</span></Link></div>
      <div className="card shadow-sm"><div className="card-body p-4"><h5 className="mb-3">{title}</h5>{children}</div></div>
    </div>
  );
}

/**
 * Etiketi alana bağlar (htmlFor/id): ekran okuyucu alanın adını okur, etikete tıklamak alana odaklar.
 * Doğrudan çocuk olan ilk input/select/textarea otomatik bağlanır; iç içe yapılarda inputId verilir.
 */
function Field({ label, children, hint, inputId }) {
  const autoId = useId();
  let id = inputId;
  let linked = Boolean(inputId);
  const kids = Children.map(children, (c) => {
    if (linked || !isValidElement(c) || !['input', 'select', 'textarea'].includes(c.type)) return c;
    linked = true;
    id = c.props.id ?? autoId;
    return cloneElement(c, { id });
  });
  return (
    <div className="mb-3">
      <label className="form-label small fw-semibold" htmlFor={id}>{label}</label>
      {kids}
      {hint && <div className="form-text">{hint}</div>}
    </div>
  );
}

// ---------- Şifre kuralları (backend Identity ayarlarıyla aynı: en az 8 karakter, 1 rakam, 1 büyük harf) ----------
export const PASSWORD_RULES = [
  { test: (p) => p.length >= 8, text: 'En az 8 karakter' },
  { test: (p) => /\d/.test(p), text: 'En az 1 rakam' },
  { test: (p) => /\p{Lu}/u.test(p), text: 'En az 1 büyük harf' },
];

/** Hata yoksa null, varsa Türkçe hata mesajı döner. */
export function passwordError(password, confirm) {
  const missing = PASSWORD_RULES.filter((r) => !r.test(password)).map((r) => r.text.toLowerCase());
  if (missing.length) return `Şifre kurallara uymuyor: ${missing.join(', ')}.`;
  if (password !== confirm) return 'Girilen şifreler eşleşmiyor.';
  return null;
}

export function PasswordFields({ password, confirm, onPassword, onConfirm }) {
  const mismatch = confirm.length > 0 && password !== confirm;
  return (
    <>
      <Field label="Şifre (en az 8 karakter, 1 rakam, 1 büyük harf)">
        <input type="password" className="form-control" required minLength={8} autoComplete="new-password" value={password} onChange={onPassword} />
        {password.length > 0 && (
          <ul className="list-unstyled small mt-1 mb-0">
            {PASSWORD_RULES.map((r) => {
              const ok = r.test(password);
              return <li key={r.text} className={ok ? 'text-success' : 'text-danger'}>{ok ? '✓' : '✗'} {r.text}</li>;
            })}
          </ul>
        )}
      </Field>
      <Field label="Şifre tekrar">
        <input type="password" className={`form-control${mismatch ? ' is-invalid' : ''}${confirm && !mismatch ? ' is-valid' : ''}`}
          required autoComplete="new-password" value={confirm} onChange={onConfirm} />
        {mismatch && <div className="invalid-feedback">Şifreler eşleşmiyor.</div>}
      </Field>
    </>
  );
}

// ---------- E-posta + doğrulama kodu ----------
// verified değişince üst bileşene bildirir; e-posta değiştirilirse doğrulama sıfırlanır.
function EmailVerifyField({ email, onEmail, code, onCode, verified, setVerified }) {
  const [sent, setSent] = useState(false);
  const [busy, setBusy] = useState(false);
  const [msg, setMsg] = useState({ type: '', text: '' });
  const [cooldown, setCooldown] = useState(0);
  const emailId = useId();

  useEffect(() => {
    if (cooldown <= 0) return;
    const t = setTimeout(() => setCooldown((c) => c - 1), 1000);
    return () => clearTimeout(t);
  }, [cooldown]);

  const changeEmail = (e) => {
    onEmail(e);
    if (verified || sent) { setVerified(false); setSent(false); onCode({ target: { value: '' } }); setMsg({ type: '', text: '' }); }
  };

  const sendCode = async () => {
    if (!/^\S+@\S+\.\S+$/.test(email)) return setMsg({ type: 'danger', text: 'Geçerli bir e-posta adresi girin.' });
    setBusy(true); setMsg({ type: '', text: '' });
    try {
      await http.post('/auth/email-code/send', { email });
      setSent(true); setCooldown(60);
      setMsg({ type: 'info', text: `${email} adresine 6 haneli doğrulama kodu gönderildi.` });
    } catch (ex) { setMsg({ type: 'danger', text: errorMessage(ex) }); } finally { setBusy(false); }
  };

  const verify = async () => {
    setBusy(true);
    try {
      await http.post('/auth/email-code/verify', { email, code });
      setVerified(true);
      setMsg({ type: 'success', text: 'E-posta adresiniz doğrulandı.' });
    } catch (ex) { setMsg({ type: 'danger', text: errorMessage(ex) }); } finally { setBusy(false); }
  };

  return (
    <Field label="E-posta" inputId={emailId}>
      <div className="input-group">
        <input id={emailId} type="email" className={`form-control${verified ? ' is-valid' : ''}`} required autoComplete="email" value={email} onChange={changeEmail} />
        {!verified && (
          <button type="button" className="btn btn-outline-secondary" onClick={sendCode} disabled={busy || !email || cooldown > 0}>
            {cooldown > 0 ? `Tekrar gönder (${cooldown})` : sent ? 'Tekrar gönder' : 'Kod gönder'}
          </button>
        )}
      </div>
      {sent && !verified && (
        <div className="input-group mt-2">
          <input className="form-control" inputMode="numeric" maxLength={6} placeholder="6 haneli kod" value={code}
            onChange={(e) => onCode({ target: { value: e.target.value.replace(/\D/g, '') } })} />
          <button type="button" className="btn btn-mg" onClick={verify} disabled={busy || code.length !== 6}>Doğrula</button>
        </div>
      )}
      {msg.text && <div className={`small mt-1 text-${msg.type === 'info' ? 'muted' : msg.type}`}>{verified ? '✓ ' : ''}{msg.text}</div>}
    </Field>
  );
}

/** Koordinattan il/ilçe bulur (OpenStreetMap Nominatim ters geocoding). */
async function reverseGeocode(lat, lon) {
  const url = `https://nominatim.openstreetmap.org/reverse?format=jsonv2&zoom=10&addressdetails=1&accept-language=tr&lat=${lat}&lon=${lon}`;
  const res = await fetch(url, { headers: { Accept: 'application/json' } });
  if (!res.ok) throw new Error('geocode');
  const a = (await res.json()).address || {};
  const city = a.province || a.state || a.city || '';
  // Türkiye'de ilçe genelde "town" alanında gelir (zoom=10). Mahalleye (suburb) düşülmez.
  const district = a.town || a.county || a.city_district || a.municipality || (a.city && a.city !== city ? a.city : '');
  return { city: city.replace(/\s+İli$/i, ''), district: district.replace(/\s+İlçesi$/i, '') };
}

export function Login() {
  const { login } = useAuth();
  const nav = useNavigate();
  const loc = useLocation();
  const [f, setF] = useState({ email: '', password: '' });
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);

  const submit = async (e) => {
    e.preventDefault();
    setErr(''); setBusy(true);
    try {
      const u = await login(f.email, f.password);
      nav(loc.state?.from && u.roles.includes('Customer') ? loc.state.from : homePathFor(u), { replace: true });
    } catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
  };
  return (
    <AuthCard title="Giriş yap">
      <ErrorBox message={err} />
      <form onSubmit={submit}>
        <Field label="E-posta"><input type="email" className="form-control" required value={f.email} onChange={(e) => setF({ ...f, email: e.target.value })} /></Field>
        <Field label="Şifre"><input type="password" className="form-control" required value={f.password} onChange={(e) => setF({ ...f, password: e.target.value })} /></Field>
        <button className="btn btn-mg w-100" disabled={busy}>{busy ? 'Giriş yapılıyor...' : 'Giriş yap'}</button>
      </form>
      <hr />
      <div className="small text-center">Hesabın yok mu? <Link to="/kayit">Müşteri olarak kayıt ol</Link> · <Link to="/market-kayit">Market başvurusu</Link></div>
    </AuthCard>
  );
}

export function RegisterCustomer() {
  const { registerCustomer } = useAuth();
  const nav = useNavigate();
  const [f, setF] = useState({ fullName: '', email: '', emailCode: '', phone: '', password: '', confirmPassword: '' });
  const [emailVerified, setEmailVerified] = useState(false);
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const set = (k) => (e) => { const v = e.target.value; setF((s) => ({ ...s, [k]: v })); };

  const submit = async (e) => {
    e.preventDefault();
    setErr('');
    if (!emailVerified) return setErr('Lütfen önce e-posta adresinizi doğrulayın.');
    const pwErr = passwordError(f.password, f.confirmPassword);
    if (pwErr) return setErr(pwErr);
    setBusy(true);
    try { await registerCustomer(f); nav('/', { replace: true }); }
    catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
  };
  return (
    <AuthCard title="Müşteri kaydı">
      <ErrorBox message={err} />
      <form onSubmit={submit}>
        <Field label="Ad soyad"><input className="form-control" required minLength={2} value={f.fullName} onChange={set('fullName')} /></Field>
        <EmailVerifyField email={f.email} onEmail={set('email')} code={f.emailCode} onCode={set('emailCode')}
          verified={emailVerified} setVerified={setEmailVerified} />
        <Field label="Telefon"><input className="form-control" value={f.phone} onChange={set('phone')} /></Field>
        <PasswordFields password={f.password} confirm={f.confirmPassword} onPassword={set('password')} onConfirm={set('confirmPassword')} />
        <button className="btn btn-mg w-100" disabled={busy || !emailVerified}>{busy ? 'Kaydediliyor...' : 'Kayıt ol'}</button>
        {!emailVerified && <div className="small text-muted text-center mt-2">Kayıt olmak için e-posta adresinizi doğrulayın.</div>}
      </form>
      <div className="small text-center mt-3">Zaten hesabın var mı? <Link to="/giris">Giriş yap</Link></div>
    </AuthCard>
  );
}

export function RegisterOwner() {
  const { registerOwner } = useAuth();
  const nav = useNavigate();
  const [f, setF] = useState({ fullName: '', email: '', emailCode: '', phone: '', password: '', confirmPassword: '', marketName: '', marketPhone: '', city: '', district: '', addressLine: '', latitude: '', longitude: '', description: '' });
  const [emailVerified, setEmailVerified] = useState(false);
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const [locating, setLocating] = useState(false);
  const [locMsg, setLocMsg] = useState('');
  const set = (k) => (e) => { const v = e.target.value; setF((s) => ({ ...s, [k]: v })); };

  const locate = () => {
    if (!navigator.geolocation) return setErr('Tarayıcınız konum desteği sunmuyor.');
    setErr(''); setLocMsg(''); setLocating(true);
    navigator.geolocation.getCurrentPosition(
      async (p) => {
        const lat = p.coords.latitude.toFixed(6), lon = p.coords.longitude.toFixed(6);
        setF((s) => ({ ...s, latitude: lat, longitude: lon }));
        try {
          const { city, district } = await reverseGeocode(lat, lon);
          setF((s) => ({ ...s, city: city || s.city, district: district || s.district }));
          setLocMsg(city || district
            ? `Konum bulundu: ${[district, city].filter(Boolean).join(' / ')}. Lütfen kontrol edip açık adresi yazın.`
            : 'Koordinatlar alındı ama il/ilçe bulunamadı, lütfen elle girin.');
        } catch {
          setLocMsg('Koordinatlar alındı ama il/ilçe bilgisi getirilemedi, lütfen elle girin.');
        } finally { setLocating(false); }
      },
      () => { setLocating(false); setErr('Konum alınamadı. Konum iznini kontrol edin veya bilgileri elle girin.'); },
      { enableHighAccuracy: true, timeout: 15000 }
    );
  };

  const submit = async (e) => {
    e.preventDefault();
    setErr('');
    if (!emailVerified) return setErr('Lütfen önce e-posta adresinizi doğrulayın.');
    const pwErr = passwordError(f.password, f.confirmPassword);
    if (pwErr) return setErr(pwErr);
    if (f.latitude === '' || f.longitude === '') return setErr('Market konumu (enlem/boylam) gereklidir.');
    setBusy(true);
    try { await registerOwner({ ...f, latitude: Number(f.latitude), longitude: Number(f.longitude) }); nav('/panel', { replace: true }); }
    catch (ex) { setErr(errorMessage(ex)); } finally { setBusy(false); }
  };
  return (
    <AuthCard title="Market başvurusu">
      <p className="text-muted small">Başvurunuz sistem yöneticisi tarafından onaylandıktan sonra market panelini kullanabilirsiniz.</p>
      <ErrorBox message={err} />
      <form onSubmit={submit}>
        <h6 className="text-mg">Hesap bilgileri</h6>
        <Field label="Ad soyad"><input className="form-control" required value={f.fullName} onChange={set('fullName')} /></Field>
        <EmailVerifyField email={f.email} onEmail={set('email')} code={f.emailCode} onCode={set('emailCode')}
          verified={emailVerified} setVerified={setEmailVerified} />
        <PasswordFields password={f.password} confirm={f.confirmPassword} onPassword={set('password')} onConfirm={set('confirmPassword')} />
        <h6 className="text-mg mt-4">Market bilgileri</h6>
        <Field label="Market adı"><input className="form-control" required value={f.marketName} onChange={set('marketName')} /></Field>
        <Field label="Market telefonu"><input className="form-control" required value={f.marketPhone} onChange={set('marketPhone')} /></Field>
        <button type="button" className="btn btn-outline-secondary btn-sm mb-2" onClick={locate} disabled={locating}>
          {locating ? 'Konum alınıyor...' : '📍 Mevcut konumumu kullan'}
        </button>
        {locMsg && <div className="small text-muted mb-2">{locMsg}</div>}
        <div className="row">
          <div className="col"><Field label="İl"><input className="form-control" required value={f.city} onChange={set('city')} /></Field></div>
          <div className="col"><Field label="İlçe"><input className="form-control" required value={f.district} onChange={set('district')} /></Field></div>
        </div>
        <Field label="Açık adres (mahalle, cadde/sokak, no)"><input className="form-control" required placeholder="Örn. Atatürk Mah. Cumhuriyet Cad. No: 12" value={f.addressLine} onChange={set('addressLine')} /></Field>
        <div className="row">
          <div className="col"><Field label="Enlem *"><input className="form-control" required inputMode="decimal" placeholder="ör. 40.9870" value={f.latitude} onChange={set('latitude')} /></Field></div>
          <div className="col"><Field label="Boylam *"><input className="form-control" required inputMode="decimal" placeholder="ör. 29.0250" value={f.longitude} onChange={set('longitude')} /></Field></div>
        </div>
        <div className="form-text mt-n2 mb-3">Konum zorunludur: eve teslimat mesafesi bu noktaya göre hesaplanır. "📍 Mevcut konumumu kullan" ile otomatik doldurabilir ya da haritadan kopyalayabilirsiniz.</div>
        <button className="btn btn-mg w-100" disabled={busy || !emailVerified}>{busy ? 'Gönderiliyor...' : 'Başvuruyu gönder'}</button>
        {!emailVerified && <div className="small text-muted text-center mt-2">Başvuru için e-posta adresinizi doğrulayın.</div>}
      </form>
      <div className="small text-center mt-3"><Link to="/giris">Giriş yap</Link></div>
    </AuthCard>
  );
}
