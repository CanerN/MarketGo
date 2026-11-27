import { createContext, useCallback, useContext, useRef, useState } from 'react';
import { Modal } from '../components/ui';

const ConfirmContext = createContext(null);

/**
 * Tarayıcının window.confirm penceresi yerine uygulamanın kendi modal'ı.
 * Kullanım: const confirm = useConfirm(); if (!(await confirm('Silinsin mi?'))) return;
 * Seçenekli: confirm({ title, message, confirmText, cancelText, danger })
 */
export const useConfirm = () => useContext(ConfirmContext);

export function ConfirmProvider({ children }) {
  const [dialog, setDialog] = useState(null);
  const resolver = useRef(null);

  const confirm = useCallback((opts) => {
    const o = typeof opts === 'string' ? { message: opts } : opts;
    resolver.current?.(false); // açık bir onay varsa iptal sayılır
    return new Promise((resolve) => {
      resolver.current = resolve;
      setDialog({ title: 'Onay', confirmText: 'Evet', cancelText: 'Vazgeç', danger: true, ...o });
    });
  }, []);

  const close = (result) => {
    resolver.current?.(result);
    resolver.current = null;
    setDialog(null);
  };

  return (
    <ConfirmContext.Provider value={confirm}>
      {children}
      {dialog && (
        <Modal
          title={dialog.title}
          onClose={() => close(false)}
          footer={
            <>
              <button className="btn btn-outline-secondary" onClick={() => close(false)}>{dialog.cancelText}</button>
              <button className={`btn ${dialog.danger ? 'btn-danger' : 'btn-success'}`} autoFocus onClick={() => close(true)}>{dialog.confirmText}</button>
            </>
          }
        >
          <p className="mb-0">{dialog.message}</p>
        </Modal>
      )}
    </ConfirmContext.Provider>
  );
}
