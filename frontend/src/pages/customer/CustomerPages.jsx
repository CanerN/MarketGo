import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import http, { errorMessage } from '../../api/http';
import { useAuth } from '../../context/AuthContext';
import { useCart } from '../../context/CartContext';
import { useToast } from '../../context/ToastContext';
import { useConfirm } from '../../context/ConfirmContext';
import { Empty, ErrorBox, PageHeader, PaymentBadge, Spinner, StatusBadge } from '../../components/ui';
import { dateTime, money, PAYMENT_OPTION, qty, REFUND_STATUS, unitLabel } from '../../utils';
import { FavoriteButton, ReviewModal, ReviewsSection, Stars } from '../../components/engagement';
import { ArrowLeft, Bike, Clock, MapPin, Phone, ShoppingCart, Store } from 'lucide-react';
import { MarketCover, RatingText, StatusPill } from '../../components/customer';

export function MarketDetail() {
  const { id } = useParams();
  const cart = useCart();
  const toast = useToast();
  const confirm = useConfirm();
  const [market, setMarket] = useState(null);
  const [cats, setCats] = useState([]);
  const [products, setProducts] = useState(null);
  const [search, setSearch] = useState('');
  const [catId, setCatId] = useState('');
  const [amounts, setAmounts] = useState({});
  const [err, setErr] = useState('');

  const [hours, setHours] = useState(null);
  const [showHours, setShowHours] = useState(false);
  useEffect(() => {
    http.get(`/shop/markets/${id}`).then((r) => setMarket(r.data)).catch((e) => setErr(errorMessage(e)));
    http.get('/shop/categories').then((r) => setCats(r.data)).catch(() => {});
    http.get(`/shop/markets/${id}/working-hours`).then((r) => setHours(r.data)).catch(() => {});
  }, [id]);
  useEffect(() => {
    const t = setTimeout(() => {
      http.get(`/shop/markets/${id}/products`, { params: { search: search || undefined, categoryId: catId || undefined } })
        .then((r) => setProducts(r.data)).catch((e) => setErr(errorMessage(e)));
    }, 250);
    return () => clearTimeout(t);
  }, [id, search, catId]);

  const add = async (p) => {
    const q = Number(amounts[p.marketProductId] ?? (p.unit === 'Kilogram' ? 0.5 : 1));
    if (!(q > 0)) return toast.error('Geçerli bir miktar girin.');
    if (p.unit !== 'Kilogram' && !Number.isInteger(q)) return toast.error('Bu ürün adet cinsindendir, tam sayı girin.');
    if (cart.cart.market && cart.cart.market.id !== market.id && cart.cart.items.length > 0 &&
        !(await confirm({ title: 'Sepet değişecek', message: `Sepetinizde "${cart.cart.market.name}" marketinden ürünler var. Sepet boşaltılıp bu markete geçilsin mi?`, confirmText: 'Sepeti boşalt ve ekle', danger: false }))) return;
    if (cart.cart.market && cart.cart.market.id !== market.id) cart.clear();
    cart.add(market, p, q);
    toast.success(`${p.name} sepete eklendi.`);
  };

  if (err && !market) return <ErrorBox message={err} />;
  if (!market) return <Spinner />;
  return (
    <>
      <Link to="/marketler" className="small text-decoration-none d-inline-flex align-items-center gap-1 mb-2"><ArrowLeft size={15} aria-hidden="true" />Marketler</Link>
      <div className="cx-store-head">
        <div className="cx-store-cover">
          {market.imageUrl ? <img src={market.imageUrl} alt="" /> : <MarketCover id={market.id} name={market.name} />}
          <div className="cx-cover-badges"><StatusPill status={market.openStatus} /></div>
          <div className="cx-fav"><FavoriteButton marketId={market.id} isFavorite={market.isFavorite} size="md" /></div>
        </div>
        <div className="cx-store-body">
          <h1 className="h3 fw-bold mb-1">{market.name}</h1>
          <div className="d-flex flex-wrap gap-3 align-items-center">
            <RatingText average={market.averageRating} count={market.reviewCount} />
            {market.openStatus?.detail && <span className="cx-meta"><Clock size={14} aria-hidden="true" />{market.openStatus.detail}</span>}
            {hours?.hasSchedule && <button className="btn btn-link btn-sm p-0" aria-expanded={showHours} onClick={() => setShowHours((v) => !v)}>Çalışma saatleri {showHours ? '▲' : '▼'}</button>}
          </div>
          <div className="d-flex flex-wrap gap-3 mt-2">
            <span className="cx-meta"><MapPin size={14} aria-hidden="true" />{market.addressLine}, {market.district}/{market.city}</span>
            <a className="cx-meta text-decoration-none" href={`tel:${market.phone}`}><Phone size={14} aria-hidden="true" />{market.phone}</a>
          </div>
          <div className="cx-tags">
            <span className="cx-tag"><Store size={12} aria-hidden="true" />Gel-Al · online ödeme</span>
            {market.homeDeliveryEnabled
              ? <span className="cx-tag delivery"><Bike size={12} aria-hidden="true" />Eve Teslimat{Number(market.deliveryFee) > 0 ? ` · ${money(market.deliveryFee)}` : ' · ücretsiz'}{Number(market.minDeliveryOrderAmount) > 0 ? ` · min. ${money(market.minDeliveryOrderAmount)}` : ''}</span>
              : <span className="cx-tag">Eve teslimat yok</span>}
          </div>
        </div>
      </div>
      {market.openStatus && !market.openStatus.canOrder && (
        <div className="alert alert-warning py-2 small">Market şu anda sipariş almıyor ({market.openStatus.label.toLowerCase()}). Ürünlere göz atabilirsiniz; sipariş market açıldığında verilebilir.</div>
      )}
      {showHours && hours && (
        <div className="card mb-3" style={{ maxWidth: 420 }}><div className="card-body py-2">
          <table className="table table-sm mb-0"><tbody>
            {[1, 2, 3, 4, 5, 6, 0].map((d) => { const h = hours.days[d]; return (
              <tr key={d} className={new Date().getDay() === d ? 'fw-semibold' : ''}>
                <td>{h.dayName}</td>
                <td className="text-end">{h.isClosed ? <span className="text-muted">Kapalı</span> : `${h.openTime} – ${h.closeTime}${h.overnight ? ' (ertesi gün)' : ''}`}</td>
              </tr>); })}
          </tbody></table>
          <div className="small text-muted">Saatler Türkiye saatidir.</div>
        </div></div>
      )}
      <div className="row g-2 mb-3">
        <div className="col-md-8"><input className="form-control" placeholder="Ürün ara..." value={search} onChange={(e) => setSearch(e.target.value)} /></div>
        <div className="col-md-4"><select className="form-select" value={catId} onChange={(e) => setCatId(e.target.value)}>
          <option value="">Tüm kategoriler</option>{cats.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}</select></div>
      </div>
      <ErrorBox message={err} />
      {!products ? (
        <div className="row g-3 row-cols-2 row-cols-md-3 row-cols-xl-4">{Array.from({ length: 8 }).map((_, i) => <div className="col" key={i}><div className="cx-skel" style={{ height: 240, borderRadius: 16 }} /></div>)}</div>
      ) : products.length === 0 ? <Empty icon="🛒" title="Ürün bulunamadı" /> : (
        <div className="row g-3 row-cols-2 row-cols-md-3 row-cols-xl-4">
          {products.map((p) => {
            const out = p.available <= 0;
            return (
              <div className="col" key={p.marketProductId}>
                <div className="cx-product">
                  <div className="cx-product-img">{p.imageUrl ? <img src={p.imageUrl} alt={p.name} loading="lazy" /> : <ShoppingCart size={36} aria-hidden="true" />}</div>
                  <div className="cx-product-body">
                  <div className="small text-muted">{p.categoryName}</div>
                  <div className="fw-bold lh-sm">{p.name}</div>
                  {p.brandName && <div className="small text-muted">{p.brandName}</div>}
                  <div className="cx-price my-1">{money(p.price)} <span className="small fw-normal text-muted">/ {unitLabel(p.unit)}</span></div>
                  {out ? <span className="badge text-bg-secondary align-self-start">Stokta yok</span> : (
                    <>
                      <div className="small text-muted mb-2">Stok: {qty(p.available, p.unit)}{p.unit !== 'Kilogram' && ' adet'}</div>
                      <div className="input-group input-group-sm mt-auto">
                        <input type="number" min="0" step={p.unit === 'Kilogram' ? '0.1' : '1'} className="form-control"
                          value={amounts[p.marketProductId] ?? (p.unit === 'Kilogram' ? 0.5 : 1)}
                          onChange={(e) => setAmounts({ ...amounts, [p.marketProductId]: e.target.value })} />
                        <button className="btn btn-mg" disabled={!market.isAcceptingOrders} onClick={() => add(p)} aria-label={`${p.name} sepete ekle`}><ShoppingCart size={15} aria-hidden="true" /><span className="d-none d-sm-inline ms-1">Ekle</span></button>
                      </div>
                    </>
                  )}
                </div></div>
              </div>
            );
          })}
        </div>
      )}
      <ReviewsSection marketId={market.id} />
    </>
  );
}

/** Ödeme bekleyen sipariş için ödeme kuruluşunun sayfasını açar. */
async function goToPayment(orderId) {
  const { data } = await http.post(`/shop/orders/${orderId}/pay`);
  window.location.assign(data.paymentPageUrl);
}

function TestPaymentNote() {
  return (
    <div className="alert alert-dark small py-2 mb-2">
      <strong>Test ortamı:</strong> Ödemeler iyzico test (sandbox) ortamında alınır; <strong>gerçek para çekilmez ve gerçek tahsilat değildir.</strong>{' '}
      iyzico'nun test kartını kullanabilirsiniz (ör. 5528 7900 0000 0008, ileri bir son kullanma tarihi, CVC 123).
    </div>
  );
}

export function Cart() {
  const { cart, setQuantity, remove, clear, total } = useCart();
  const { user } = useAuth();
  const nav = useNavigate();
  const toast = useToast();
  const [params] = useSearchParams();
  const returnedAddressId = Number(params.get('adres')) || null; // profilden yeni adresle dönüldüyse
  const [market, setMarket] = useState(null);
  const [payCfg, setPayCfg] = useState(null);
  const [type, setType] = useState(returnedAddressId ? 'HomeDelivery' : 'Pickup');
  const [payment, setPayment] = useState('Online');
  const [addresses, setAddresses] = useState(null);
  const [phone, setPhone] = useState(undefined);
  const [addressId, setAddressId] = useState(returnedAddressId);
  const [check, setCheck] = useState(null); // {deliverable, reason, distanceKm} | null
  const [note, setNote] = useState('');
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const reqId = useRef(crypto.randomUUID()); // çift tıklama/yeniden deneme için idempotency anahtarı

  useEffect(() => {
    if (!cart.market) return;
    http.get(`/shop/markets/${cart.market.id}`).then((r) => setMarket(r.data)).catch((e) => setErr(errorMessage(e)));
    http.get('/shop/payment-config').then((r) => setPayCfg(r.data)).catch(() => setPayCfg({ onlinePaymentAvailable: false }));
  }, [cart.market]);

  // Gel-Al'da yalnızca online ödeme var
  useEffect(() => { if (type === 'Pickup') setPayment('Online'); }, [type]);

  const delivery = type === 'HomeDelivery';
  const isCustomer = !!user?.roles.includes('Customer');

  // Eve teslimat: kayıtlı adresler + telefon (kurye için) profilden gelir
  useEffect(() => {
    if (!delivery || !isCustomer) return;
    http.get('/me/addresses').then((r) => {
      setAddresses(r.data);
      setAddressId((cur) => (r.data.some((a) => a.id === cur) ? cur : (r.data.find((a) => a.isDefault) ?? r.data[0])?.id ?? null));
    }).catch((e) => setErr(errorMessage(e)));
    http.get('/me/profile').then((r) => setPhone(r.data.phone ?? null)).catch(() => {});
  }, [delivery, isCustomer]);

  // Seçilen adres marketin teslimat bölgesinde mi? (sunucu sipariş anında tekrar kontrol eder)
  useEffect(() => {
    setCheck(null);
    if (!delivery || !addressId || !cart.market) return;
    http.get(`/shop/markets/${cart.market.id}/delivery-check`, { params: { addressId } })
      .then((r) => setCheck(r.data)).catch((e) => setCheck({ deliverable: false, reason: errorMessage(e) }));
  }, [delivery, addressId, cart.market]);

  const addAddress = () => nav('/profilim?yeniAdres=1&donus=/sepet');
  const fee = delivery ? Number(market?.deliveryFee ?? 0) : 0;
  const minAmount = Number(market?.minDeliveryOrderAmount ?? 0);
  const onlineOk = !!payCfg?.onlinePaymentAvailable;
  const belowMin = delivery && minAmount > 0 && total < minAmount;

  const validate = () => {
    if (payment === 'Online' && !onlineOk) return 'Online ödeme şu anda kullanılamıyor.';
    if (delivery) {
      if (!market?.homeDeliveryEnabled) return 'Bu market eve teslimat yapmıyor.';
      if (!addresses?.length) return 'Henüz kayıtlı teslimat adresiniz bulunmuyor. Sipariş oluşturabilmek için profilinizden bir teslimat adresi eklemeniz gerekiyor.';
      if (!addressId) return 'Lütfen bir teslimat adresi seçin.';
      if (check && !check.deliverable) return check.reason;
      if (!phone) return 'Kuryenin size ulaşabilmesi için profilinize telefon numaranızı ekleyin.';
      if (belowMin) return `Eve teslimat için minimum sepet tutarı ${money(minAmount)}.`;
    }
    return null;
  };

  const submit = async () => {
    if (!user) return nav('/giris', { state: { from: '/sepet' } });
    if (!user.roles.includes('Customer')) return setErr('Sipariş vermek için müşteri hesabıyla giriş yapmalısınız.');
    const v = validate();
    if (v) return setErr(v);
    setErr(''); setBusy(true);
    let order;
    try {
      const { data } = await http.post('/shop/orders', {
        marketId: cart.market.id,
        items: cart.items.map((i) => ({ marketProductId: i.marketProductId, quantity: i.quantity })),
        orderType: type, paymentOption: payment, customerNote: note || null, clientRequestId: reqId.current,
        ...(delivery ? { deliveryAddressId: addressId } : {})
      });
      order = data;
    } catch (e) { setErr(errorMessage(e)); setBusy(false); return; }

    // Sipariş oluştu (stok ayrıldı): sepet boşaltılır
    clear();
    reqId.current = crypto.randomUUID();
    if (order.status !== 'AwaitingPayment') {
      toast.success(`Siparişiniz markete iletildi: ${order.orderNumber}`);
      return nav('/siparislerim');
    }
    try { await goToPayment(order.id); } // ödeme kuruluşunun sayfasına yönlendirilir
    catch (e) {
      toast.error(`Sipariş oluşturuldu ancak ödeme sayfası açılamadı: ${errorMessage(e)} "Siparişlerim" sayfasından tekrar deneyebilirsiniz.`);
      nav('/siparislerim');
    }
  };

  if (cart.items.length === 0) return <Empty icon="🛒" title="Sepetiniz boş"><Link to="/">Marketlere göz at</Link></Empty>;
  const TypeCard = ({ value, title, desc, disabled }) => (
    <div className="col-sm-6">
      <button type="button" disabled={disabled} onClick={() => setType(value)}
        className={`card w-100 h-100 text-start p-3 ${type === value ? 'border-success border-2 bg-success-subtle' : ''}`} style={{ opacity: disabled ? 0.55 : 1 }}>
        <div className="fw-semibold">{title}</div>
        <div className="small text-muted">{desc}</div>
      </button>
    </div>
  );
  const PayRadio = ({ value, title, desc, disabled }) => (
    <div className="form-check mb-2">
      <input id={`pay-${value}`} type="radio" className="form-check-input" name="pay" disabled={disabled} checked={payment === value} onChange={() => setPayment(value)} />
      <label htmlFor={`pay-${value}`} className="form-check-label">{title}<div className="small text-muted">{desc}</div></label>
    </div>
  );

  return (
    <>
      <PageHeader title="Sepetim"><button className="btn btn-outline-danger btn-sm" onClick={clear}>Sepeti boşalt</button></PageHeader>
      <div className="text-muted mb-3">Market: <strong>{cart.market?.name}</strong></div>
      <div className="card mb-3"><div className="table-responsive"><table className="table align-middle mb-0">
        <thead><tr><th>Ürün</th><th style={{ width: 150 }}>Miktar</th><th className="text-end">Fiyat</th><th className="text-end">Tutar</th><th /></tr></thead>
        <tbody>{cart.items.map((i) => (
          <tr key={i.marketProductId}>
            <td>{i.name}</td>
            <td><input type="number" className="form-control form-control-sm" min="0" step={i.unit === 'Kilogram' ? '0.1' : '1'} value={i.quantity}
              onChange={(e) => setQuantity(i.marketProductId, Number(e.target.value))} /></td>
            <td className="text-end">{money(i.price)}</td>
            <td className="text-end">{money(i.price * i.quantity)}</td>
            <td className="text-end"><button className="btn btn-sm btn-link text-danger" onClick={() => remove(i.marketProductId)}>Kaldır</button></td>
          </tr>))}
        </tbody>
      </table></div></div>

      <h6 className="mt-4">Teslimat şekli</h6>
      <div className="row g-2 mb-3">
        <TypeCard value="Pickup" title="🏪 Gel-Al" desc="Siparişiniz hazırlanır, markete gelip hazır teslim alırsınız. Ödeme uygulamadan online yapılır." />
        <TypeCard value="HomeDelivery" title="🛵 Eve teslimat" disabled={!market?.homeDeliveryEnabled}
          desc={market?.homeDeliveryEnabled
            ? `Marketin kendi kuryesi adresinize getirir.${Number(market.deliveryFee) > 0 ? ` Teslimat ücreti ${money(market.deliveryFee)}.` : ' Teslimat ücretsiz.'}${minAmount > 0 ? ` Min. sepet ${money(minAmount)}.` : ''}`
            : 'Bu market eve teslimat hizmeti sunmuyor.'} />
      </div>

      {delivery && (
        <div className="card mb-3"><div className="card-body">
          <h6>Teslimat Adresi Seç</h6>
          {!user ? (
            <div className="small">Kayıtlı adreslerinizi görmek için <Link to="/giris" state={{ from: '/sepet' }}>giriş yapın</Link>.</div>
          ) : !isCustomer ? (
            <div className="small text-danger">Sipariş vermek için müşteri hesabıyla giriş yapmalısınız.</div>
          ) : !addresses ? <Spinner text="Adresleriniz yükleniyor..." /> : addresses.length === 0 ? (
            <div className="alert alert-warning mb-0">
              Henüz kayıtlı teslimat adresiniz bulunmuyor. Sipariş oluşturabilmek için profilinizden bir teslimat adresi eklemeniz gerekiyor.
              <div className="mt-2"><button className="btn btn-mg btn-sm" onClick={addAddress}>Adres Ekle</button></div>
            </div>
          ) : (
            <>
              {addresses.map((a) => (
                <label key={a.id} className={`d-flex gap-2 border rounded p-2 mb-2 ${addressId === a.id ? 'border-success bg-success-subtle' : ''}`} style={{ cursor: 'pointer' }}>
                  <input type="radio" name="addr" className="form-check-input mt-1" checked={addressId === a.id} onChange={() => setAddressId(a.id)} />
                  <div>
                    <strong>{a.title}</strong>{a.isDefault && <span className="badge text-bg-success ms-2">Varsayılan</span>}
                    <div className="small">{a.fullText}</div>
                    <div className="small text-muted">{a.district} / {a.city}</div>
                  </div>
                </label>
              ))}
              {check && (check.deliverable
                ? <div className="small text-success">✓ Bu adres teslimat bölgesinde{check.distanceKm != null && ` (${check.distanceKm} km)`}.</div>
                : <div className="alert alert-danger small py-2 mb-2">{check.reason}</div>)}
              {phone === null && <div className="alert alert-warning small py-2 mt-2 mb-0">Kuryenin size ulaşabilmesi için <Link to="/profilim">profilinize telefon numaranızı ekleyin</Link>.</div>}
              <div className="d-flex gap-2 mt-2">
                {addresses.length < 5 && <button className="btn btn-outline-secondary btn-sm" onClick={addAddress}>+ Yeni adres ekle</button>}
                <Link to="/profilim" className="btn btn-link btn-sm">Adreslerimi yönet</Link>
              </div>
            </>
          )}
        </div></div>
      )}

      <h6>Ödeme</h6>
      <div className="card mb-3"><div className="card-body">
        {!delivery ? (
          <>
            <PayRadio value="Online" title="Uygulama üzerinden online ödeme" desc="Kartınızla güvenli ödeme sayfasında ödersiniz; sipariş ödeme tamamlanınca markete iletilir." disabled={!onlineOk} />
            <div className="small text-muted">Gel-Al siparişlerinde markette nakit veya POS ile ödeme yapılmaz.</div>
          </>
        ) : (
          <>
            <PayRadio value="Online" title="Uygulama üzerinden online ödeme" desc="Şimdi ödersiniz; market reddederse ya da sipariş iptal olursa tutar kartınıza iade edilir." disabled={!onlineOk} />
            <PayRadio value="CashOnDelivery" title="Kapıda nakit ödeme" desc="Teslimatta kuryeye nakit ödersiniz." />
            <PayRadio value="CardOnDelivery" title="Kapıda kartla ödeme (POS)" desc="Teslimatta kuryenin POS cihazıyla banka/kredi kartıyla ödersiniz." />
          </>
        )}
        {payCfg && !onlineOk && <div className="alert alert-warning small py-2 mb-0 mt-2">Online ödeme şu anda kullanılamıyor.{!delivery && ' Gel-Al siparişi verilemez; eve teslimat yapan marketlerde kapıda ödeme seçebilirsiniz.'}</div>}
        {payment === 'Online' && payCfg?.testMode && <div className="mt-2"><TestPaymentNote /></div>}
      </div></div>

      <div className="mb-3"><label className="form-label small fw-semibold">Sipariş notu</label>
        <input className="form-control" maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} /></div>

      <div className="card mb-3" style={{ maxWidth: 420 }}><div className="card-body">
        <div className="d-flex justify-content-between"><span>Ürünler</span><span>{money(total)}</span></div>
        {delivery && <div className="d-flex justify-content-between"><span>Teslimat ücreti</span><span>{fee > 0 ? money(fee) : 'Ücretsiz'}</span></div>}
        <div className="d-flex justify-content-between fw-bold fs-5 border-top mt-2 pt-2"><span>Toplam (tahmini)</span><span>{money(total + fee)}</span></div>
        {belowMin && <div className="small text-danger mt-1">Eve teslimat için minimum sepet tutarı {money(minAmount)}.</div>}
      </div></div>

      {market?.openStatus && !market.openStatus.canOrder && (
        <div className="alert alert-warning">
          <strong>{market.name}: {market.openStatus.label}.</strong> Şu anda sipariş verilemez.{market.openStatus.detail && ` ${market.openStatus.detail}.`} Sepetiniz korunuyor.
        </div>
      )}
      <ErrorBox message={err} />
      <button className="btn btn-mg btn-lg" disabled={busy || !market || (market.openStatus && !market.openStatus.canOrder) || (payment === 'Online' && !onlineOk) || (delivery && isCustomer && (!addresses?.length || !addressId || (check && !check.deliverable)))} onClick={submit}>
        {busy ? 'Gönderiliyor...' : payment === 'Online' ? 'Ödemeye geç' : 'Siparişi ver'}
      </button>
      <div className="form-text">Fiyat ve stok kontrolü sipariş anında sunucuda yapılır.{payment === 'Online' && ' Ödemeyi 30 dakika içinde tamamlamazsanız sipariş iptal edilir.'}</div>
    </>
  );
}

/** Sipariş adımları (müşteri takibi). */
const RANK = { AwaitingPayment: 0, Pending: 1, Approved: 2, Preparing: 3, Ready: 4, OutForDelivery: 5, Delivered: 6 };
function OrderSteps({ o }) {
  const r = RANK[o.status];
  if (r === undefined) return null; // reddedildi / iptal
  // [etiket, tamamlandığı sıra, aktif olduğu sıralar]
  const steps = [
    ...(o.paymentOption === 'Online' ? [['Ödeme', 1, [0]]] : []),
    ['Market onayı', 2, [1]],
    ['Hazırlanıyor', 4, [2, 3]],
    ...(o.orderType === 'Pickup'
      ? [['Teslim almaya hazır', 4, []], ['Teslim alındı', 6, [4]]]
      : [['Yolda', 5, [4]], ['Teslim edildi', 6, [5]]])
  ];
  return (
    <div className="d-flex flex-wrap gap-1 my-2">
      {steps.map(([label, doneAt, activeAt]) => {
        const done = r >= doneAt;
        const active = !done && activeAt.includes(r);
        return <span key={label} className={`badge rounded-pill ${done ? 'text-bg-success' : active ? 'text-bg-warning' : 'text-bg-light border text-muted'}`}>{done ? '✓ ' : ''}{label}</span>;
      })}
    </div>
  );
}

const RETURN_MSG = {
  basarili: ['success', 'Ödemeniz alındı. Siparişiniz markete iletildi; onaylandığında bildirim alacaksınız.'],
  basarisiz: ['danger', 'Ödeme tamamlanamadı. Kartınızdan para çekilmedi. "Ödemeyi tamamla" ile tekrar deneyebilir veya siparişi iptal edebilirsiniz.'],
  iade: ['warning', 'Ödemeniz alındı ancak sipariş artık geçerli olmadığı için (süre doldu / iptal edildi) tutar kartınıza iade ediliyor.'],
  kontrol: ['info', 'Ödeme sonucunuz kontrol ediliyor. Birkaç dakika içinde bu sayfada güncellenecek.']
};

export function MyOrders() {
  const toast = useToast();
  const confirm = useConfirm();
  const [params, setParams] = useSearchParams();
  const [orders, setOrders] = useState(null);
  const [err, setErr] = useState('');
  const [busyId, setBusyId] = useState(null);
  const [reviewing, setReviewing] = useState(null);
  const ret = RETURN_MSG[params.get('odeme')];
  const highlight = Number(params.get('siparis')) || null;
  const load = useCallback(() => http.get('/shop/orders').then((r) => setOrders(r.data)).catch((e) => setErr(errorMessage(e))), []);
  useEffect(() => { load(); const t = setInterval(load, 15000); return () => clearInterval(t); }, [load]);

  const cancel = async (o) => {
    const paid = o.paymentStatus === 'Paid';
    if (!(await confirm({ title: 'Siparişi iptal et', message: paid ? 'Sipariş iptal edilsin mi? Online ödemeniz kartınıza iade edilecek.' : 'Siparişi iptal etmek istiyor musunuz?', confirmText: 'İptal et', cancelText: 'Vazgeç' }))) return;
    try { await http.post(`/shop/orders/${o.id}/cancel`, { reason: 'Müşteri iptal etti' }); toast.success(paid ? 'Sipariş iptal edildi, iade başlatıldı.' : 'Sipariş iptal edildi.'); load(); }
    catch (e) { toast.error(errorMessage(e)); load(); }
  };
  const deleteReview = async (o) => {
    if (!(await confirm({ title: 'Değerlendirmeyi sil', message: 'Değerlendirmeniz silinsin mi?', confirmText: 'Sil' }))) return;
    try { await http.delete(`/shop/reviews/${o.myReview.id}`); toast.success('Değerlendirmeniz silindi.'); load(); } catch (e) { toast.error(errorMessage(e)); }
  };
  const pay = async (o) => {
    setBusyId(o.id);
    try { await goToPayment(o.id); } catch (e) { toast.error(errorMessage(e)); setBusyId(null); load(); }
  };

  return (
    <>
      <PageHeader title="Siparişlerim" />
      {ret && (
        <div className={`alert alert-${ret[0]} d-flex justify-content-between align-items-start`}>
          <span>{ret[1]}</span><button className="btn-close" aria-label="Kapat" onClick={() => setParams({})} />
        </div>
      )}
      <ErrorBox message={err} />
      {!orders ? <Spinner /> : orders.length === 0 ? <Empty icon="🧾" title="Henüz siparişiniz yok" /> : orders.map((o) => (
        <div className={`card mb-3 ${highlight === o.id ? 'border-success border-2' : ''}`} key={o.id}><div className="card-body">
          <div className="d-flex justify-content-between flex-wrap gap-2">
            <div>
              <strong>{o.orderNumber}</strong> · {o.marketName}
              <span className="badge text-bg-light border ms-2">{o.orderType === 'Pickup' ? '🏪 Gel-Al' : '🛵 Eve teslimat'}</span>
              <div className="small text-muted">{dateTime(o.createdAt)}</div>
            </div>
            <div className="text-end"><StatusBadge status={o.status} orderType={o.orderType} /><div className="fw-bold mt-1">{money(o.totalAmount)}</div></div>
          </div>
          <OrderSteps o={o} />
          <ul className="small mt-2 mb-2">
            {o.items.map((i) => <li key={i.marketProductId}>{i.name} × {qty(i.quantity, i.unit)} — {money(i.lineTotal)}</li>)}
            {o.deliveryFee > 0 && <li>Teslimat ücreti — {money(o.deliveryFee)}</li>}
          </ul>
          <div className="small mb-2">
            Ödeme: {PAYMENT_OPTION[o.paymentOption] ?? o.paymentOption} · <PaymentBadge order={o} />
            {o.cardLast4 && <span className="text-muted"> · Kart **** {o.cardLast4}</span>}
          </div>
          {o.orderType === 'HomeDelivery' && o.deliveryAddressLine && (
            <div className="small text-muted mb-2">📍 {o.deliveryAddressTitle && <strong>{o.deliveryAddressTitle}: </strong>}{o.deliveryAddressLine}, {o.deliveryDistrict}/{o.deliveryCity} · 📞 {o.deliveryPhone}</div>
          )}

          {o.status === 'AwaitingPayment' && (
            <div className="alert alert-warning py-2 small mb-2">
              Ödemeniz bekleniyor. Siparişiniz ödeme tamamlanınca markete iletilir.
              {o.expiresAt && <> {dateTime(o.expiresAt)} saatine kadar ödenmezse otomatik iptal edilir.</>}
              {o.lastPaymentError && <div className="text-danger mt-1">Son deneme başarısız: {o.lastPaymentError}</div>}
            </div>
          )}
          {o.status === 'Pending' && o.expiresAt && <div className="small text-warning mb-2">Market {dateTime(o.expiresAt)} saatine kadar onaylamazsa sipariş otomatik iptal edilir{o.paymentStatus === 'Paid' && ' ve ödemeniz iade edilir'}.</div>}
          {o.status === 'Ready' && o.orderType === 'Pickup' && (
            <div className="alert alert-success py-2 small mb-2">
              <strong>Siparişiniz teslim almaya hazır!</strong> Ödemeniz alındı; markete gidip siparişinizi teslim alabilirsiniz.
              {o.marketAddress && <div>🏪 {o.marketAddress}{o.marketPhone && ` · 📞 ${o.marketPhone}`}</div>}
            </div>
          )}
          {o.status === 'OutForDelivery' && (
            <div className="alert alert-primary py-2 small mb-2">
              <strong>Siparişiniz yolda!</strong>{o.courierName && ` Kurye: ${o.courierName}.`}
              {o.paymentOption !== 'Online' && <> Teslimatta <strong>{money(o.totalAmount)}</strong> ödeyeceksiniz ({PAYMENT_OPTION[o.paymentOption]}).</>}
            </div>
          )}
          {o.status === 'Rejected' && o.rejectionReason && <div className="small text-danger">Red nedeni: {o.rejectionReason}</div>}
          {o.status === 'Cancelled' && o.cancellationReason && <div className="small text-danger">İptal nedeni: {o.cancellationReason}</div>}
          {o.refundStatus && (
            <div className="small mt-1">
              İade: <span className={`badge text-bg-${REFUND_STATUS[o.refundStatus]?.cls ?? 'secondary'}`}>{REFUND_STATUS[o.refundStatus]?.label ?? o.refundStatus}</span>{' '}
              {money(o.refundAmount)}
              {o.refundStatus === 'Succeeded' ? ' kartınıza iade edildi; bankanıza bağlı olarak birkaç iş günü içinde hesabınıza yansır.'
                : o.refundStatus === 'Failed' ? ' — iade otomatik tamamlanamadı, ekibimiz elle işleme alacak.' : ' — iade işleniyor.'}
            </div>
          )}

          {o.status === 'Delivered' && o.myReview && (
            <div className="small border rounded p-2 mt-2 bg-light">
              Değerlendirmeniz: <Stars value={o.myReview.rating} /> {o.myReview.rating}/5
              {o.myReview.comment && <div className="fst-italic">"{o.myReview.comment}"</div>}
              {!o.myReview.isVisible && <div className="text-danger">Yönetici tarafından gizlendi: {o.myReview.hiddenReason}</div>}
            </div>
          )}
          <div className="d-flex gap-2 mt-2 flex-wrap">
            {o.status === 'Delivered' && !o.myReview && <button className="btn btn-warning btn-sm" onClick={() => setReviewing(o)}>★ Değerlendir</button>}
            {o.status === 'Delivered' && o.myReview && <>
              <button className="btn btn-outline-secondary btn-sm" onClick={() => setReviewing(o)}>Değerlendirmeyi düzenle</button>
              <button className="btn btn-outline-danger btn-sm" onClick={() => deleteReview(o)}>Sil</button></>}
            {o.status === 'AwaitingPayment' && <button className="btn btn-mg btn-sm" disabled={busyId === o.id} onClick={() => pay(o)}>{busyId === o.id ? 'Yönlendiriliyor...' : 'Ödemeyi tamamla'}</button>}
            {(o.status === 'Pending' || o.status === 'AwaitingPayment') && <button className="btn btn-outline-danger btn-sm" onClick={() => cancel(o)}>Siparişi iptal et</button>}
          </div>
        </div></div>
      ))}
      {reviewing && <ReviewModal order={reviewing} onClose={() => setReviewing(null)} onSaved={() => { setReviewing(null); load(); }} />}
    </>
  );
}
