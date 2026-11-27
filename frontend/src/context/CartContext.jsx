import { createContext, useContext, useEffect, useState } from 'react';

const CartContext = createContext(null);
export const useCart = () => useContext(CartContext);
const KEY = 'marketgo_cart';

function load() {
  try { return JSON.parse(localStorage.getItem(KEY)) ?? { market: null, items: [] }; } catch { return { market: null, items: [] }; }
}

/** Sepet yalnızca tarayıcıda tutulur (içinde gizli bilgi yok). Fiyat/stok doğrulaması sipariş anında backend'de yapılır. */
export function CartProvider({ children }) {
  const [cart, setCart] = useState(load);
  useEffect(() => { try { localStorage.setItem(KEY, JSON.stringify(cart)); } catch { /* yoksay */ } }, [cart]);

  const add = (market, product, quantity) => {
    setCart((c) => {
      const items = [...c.items];
      const i = items.findIndex((x) => x.marketProductId === product.marketProductId);
      if (i >= 0) items[i] = { ...items[i], quantity: +(items[i].quantity + quantity).toFixed(3) };
      else items.push({ marketProductId: product.marketProductId, name: product.name, unit: product.unit, price: product.price, quantity });
      return { market: { id: market.id, name: market.name }, items };
    });
  };
  const setQuantity = (id, quantity) =>
    setCart((c) => ({ ...c, items: quantity <= 0 ? c.items.filter((x) => x.marketProductId !== id) : c.items.map((x) => (x.marketProductId === id ? { ...x, quantity } : x)) }));
  const remove = (id) => setCart((c) => ({ ...c, items: c.items.filter((x) => x.marketProductId !== id) }));
  const clear = () => setCart({ market: null, items: [] });
  const total = cart.items.reduce((s, i) => s + i.price * i.quantity, 0);
  const count = cart.items.length;

  return <CartContext.Provider value={{ cart, add, setQuantity, remove, clear, total, count }}>{children}</CartContext.Provider>;
}
