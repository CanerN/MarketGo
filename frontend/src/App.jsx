import { Navigate, Route, Routes } from 'react-router-dom';
import { RequireRole } from './components/ui';
import { AdminLayout, CustomerLayout, PanelLayout } from './layouts/Layouts';
import { Login, RegisterCustomer, RegisterOwner } from './pages/auth/AuthPages';
import { Cart, MarketDetail, MyOrders } from './pages/customer/CustomerPages';
import { Home, Markets, SearchPage } from './pages/customer/HomePages';
import { Profile } from './pages/customer/ProfilePage';
import { Favorites } from './pages/customer/FavoritesPage';
import { PanelReviews } from './pages/market/EngagementPages';
import { Dashboard, MarketSettings, PanelOrders, Pos, Products, Stock } from './pages/market/PanelPages';
import { CariAccounts, Invoices, PurchaseEntry } from './pages/market/AccountingPages';
import { AdminCategories, AdminMarkets, AdminRefunds, AdminReviews } from './pages/admin/AdminPages';

export default function App() {
  return (
    <Routes>
      <Route path="/giris" element={<Login />} />
      <Route path="/kayit" element={<RegisterCustomer />} />
      <Route path="/market-kayit" element={<RegisterOwner />} />

      <Route element={<CustomerLayout />}>
        <Route path="/" element={<Home />} />
        <Route path="/marketler" element={<Markets />} />
        <Route path="/ara" element={<SearchPage />} />
        <Route path="/market/:id" element={<MarketDetail />} />
        <Route path="/sepet" element={<Cart />} />
        <Route path="/siparislerim" element={<RequireRole role="Customer"><MyOrders /></RequireRole>} />
        <Route path="/favorilerim" element={<RequireRole role="Customer"><Favorites /></RequireRole>} />
        <Route path="/profilim" element={<RequireRole role="Customer"><Profile /></RequireRole>} />
      </Route>

      <Route path="/panel" element={<RequireRole role="MarketOwner"><PanelLayout /></RequireRole>}>
        <Route index element={<Dashboard />} />
        <Route path="urunler" element={<Products />} />
        <Route path="stok" element={<Stock />} />
        <Route path="satis" element={<Pos />} />
        <Route path="siparisler" element={<PanelOrders />} />
        <Route path="ayarlar" element={<MarketSettings />} />
        <Route path="yorumlar" element={<PanelReviews />} />
        <Route path="cari" element={<CariAccounts />} />
        <Route path="alis" element={<PurchaseEntry />} />
        <Route path="faturalar" element={<Invoices />} />
      </Route>

      <Route path="/admin" element={<RequireRole role="Admin"><AdminLayout /></RequireRole>}>
        <Route index element={<AdminMarkets />} />
        <Route path="kategoriler" element={<AdminCategories />} />
        <Route path="iadeler" element={<AdminRefunds />} />
        <Route path="yorumlar" element={<AdminReviews />} />
      </Route>

      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
}
