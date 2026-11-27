const fmt = new Intl.NumberFormat('tr-TR', { style: 'currency', currency: 'TRY' });
export const money = (n) => fmt.format(Number(n ?? 0));
export const qty = (n, unit) => `${Number(n).toLocaleString('tr-TR', { maximumFractionDigits: 3 })}${unit === 'Kilogram' ? ' kg' : ''}`;
export const unitLabel = (u) => (u === 'Kilogram' ? 'kg' : 'adet');
export const dateTime = (s) => (s ? new Date(s).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' }) : '');

export const ORDER_STATUS = {
  AwaitingPayment: { label: 'Ödeme bekleniyor', cls: 'warning' },
  Pending: { label: 'Onay bekliyor', cls: 'warning' },
  Approved: { label: 'Onaylandı', cls: 'info' },
  Preparing: { label: 'Hazırlanıyor', cls: 'primary' },
  Ready: { label: 'Teslime hazır', cls: 'success' },
  OutForDelivery: { label: 'Yolda', cls: 'primary' },
  Delivered: { label: 'Teslim edildi', cls: 'secondary' },
  Rejected: { label: 'Reddedildi', cls: 'danger' },
  Cancelled: { label: 'İptal edildi', cls: 'danger' }
};
/** Sipariş türüne göre durum adı ("Hazır" Gel-Al'da "Teslim almaya hazır"dır). */
export const statusLabel = (status, orderType) => {
  if (orderType === 'Pickup' && status === 'Ready') return 'Teslim almaya hazır';
  if (orderType === 'Pickup' && status === 'Delivered') return 'Teslim alındı';
  if (orderType === 'HomeDelivery' && status === 'Ready') return 'Hazır, kuryeye verilecek';
  return ORDER_STATUS[status]?.label ?? status;
};
export const ORDER_TYPE = { Pickup: 'Gel-Al', HomeDelivery: 'Eve teslimat' };
export const PAYMENT_OPTION = {
  Online: 'Online ödeme (uygulama)', CashOnDelivery: 'Kapıda nakit', CardOnDelivery: 'Kapıda kart (POS)', PayAtStore: 'Markette ödeme'
};
export const PAYMENT_STATUS = {
  Unpaid: { label: 'Ödenmedi', cls: 'secondary' }, Paid: { label: 'Ödendi', cls: 'success' },
  Refunding: { label: 'İade ediliyor', cls: 'warning' }, Refunded: { label: 'İade edildi', cls: 'info' }
};
export const REFUND_STATUS = {
  Pending: { label: 'İade kuyrukta', cls: 'warning' }, Processing: { label: 'İade işleniyor', cls: 'warning' },
  Succeeded: { label: 'İade edildi', cls: 'info' }, Failed: { label: 'İade başarısız', cls: 'danger' }
};
export const MOVEMENT = { ManualIn: 'Manuel giriş', ManualOut: 'Manuel çıkış', Adjustment: 'Düzeltme', PosSale: 'POS satışı', OrderDelivery: 'Sipariş teslimi',
  Purchase: 'Alış', InvoiceEdit: 'Fatura düzeltme', InvoiceCancel: 'Fatura iptali' };

// ---------- Cari / fatura ----------
export const PAY_METHOD = {
  Cash: 'Nakit', Card: 'Kredi kartı', Transfer: 'Havale/EFT', OpenAccount: 'Açık hesap',
  Online: 'Online ödeme', OnlineTest: 'Online ödeme (TEST – gerçek tahsilat değil)'
};
export const CARI_TYPE = { Supplier: 'Tedarikçi', Customer: 'Müşteri', Both: 'Tedarikçi + Müşteri' };
export const CARI_MOVE = {
  Collection: 'Tahsilat', Payment: 'Ödeme', Debit: 'Borçlandırma', Credit: 'Alacaklandırma', PurchaseInvoice: 'Alış faturası'
};
/** Bakiye = borç − alacak. Pozitif: cari bize borçlu. Negatif: biz cariye borçluyuz. */
export const balanceLabel = (b) => (b > 0 ? 'Borçlu' : b < 0 ? 'Alacaklı' : 'Kapalı');
export const balanceCls = (b) => (b > 0 ? 'text-success' : b < 0 ? 'text-danger' : 'text-muted');
/** <input type="datetime-local"> değeri ↔ ISO */
export const toLocalInput = (iso) => { const d = iso ? new Date(iso) : new Date(); d.setMinutes(d.getMinutes() - d.getTimezoneOffset()); return d.toISOString().slice(0, 16); };
export const fromLocalInput = (v) => (v ? new Date(v).toISOString() : null);
