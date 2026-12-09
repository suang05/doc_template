'use client';

import { AlertCircle, CheckCircle, Info, X } from 'lucide-react';
import type React from 'react';
import { createContext, useCallback, useContext, useEffect, useState } from 'react';

export type ToastType = 'success' | 'error' | 'info';

export interface ToastProps {
  type?: ToastType;
  message: string;
  onClose: () => void;
  duration?: number;
}

export const Toast: React.FC<ToastProps> = ({
  type = 'info',
  message,
  onClose,
  duration = 4000,
}) => {
  const [paused, setPaused] = useState(false);

  useEffect(() => {
    if (duration > 0 && !paused) {
      const timer = setTimeout(onClose, duration);
      return () => clearTimeout(timer);
    }
  }, [duration, onClose, paused]);

  const config = {
    success: {
      icon: CheckCircle,
      bg: 'bg-emerald-50 border-emerald-200 text-emerald-800',
      iconColor: 'text-emerald-600',
    },
    error: {
      icon: AlertCircle,
      bg: 'bg-red-50 border-red-200 text-red-800',
      iconColor: 'text-red-600',
    },
    info: {
      icon: Info,
      bg: 'bg-sky-50 border-sky-200 text-sky-800',
      iconColor: 'text-sky-600',
    },
  }[type];

  const Icon = config.icon;
  const isError = type === 'error';

  return (
    <section
      aria-label="การแจ้งเตือน"
      className="fixed bottom-4 right-4 z-50"
      onMouseEnter={() => setPaused(true)}
      onMouseLeave={() => setPaused(false)}
      onFocusCapture={() => setPaused(true)}
      onBlurCapture={() => setPaused(false)}
    >
      <div
        role={isError ? 'alert' : 'status'}
        aria-live={isError ? 'assertive' : 'polite'}
        className={`flex items-center gap-2.5 px-3 py-2 border rounded-sm shadow-md animate-in slide-in-from-bottom-2 duration-150 text-xs font-medium ${config.bg}`}
      >
        <Icon className={`w-4 h-4 shrink-0 ${config.iconColor}`} />
        <span>{message}</span>
        <button
          type="button"
          onClick={onClose}
          aria-label="ปิดการแจ้งเตือน"
          className="ml-2 p-0.5 rounded-sm hover:opacity-75 transition-opacity text-current"
        >
          <X className="w-3.5 h-3.5" />
        </button>
      </div>
    </section>
  );
};

interface ToastContextValue {
  toast: (message: string, type?: ToastType) => void;
}

const ToastContext = createContext<ToastContextValue>({
  toast: () => undefined,
});

export function ToastProvider({ children }: { children: React.ReactNode }) {
  const [active, setActive] = useState<{ id: number; message: string; type: ToastType } | null>(
    null,
  );

  const toast = useCallback((message: string, type: ToastType = 'info') => {
    setActive({ id: Date.now(), message, type });
  }, []);

  const handleClose = useCallback(() => {
    setActive(null);
  }, []);

  return (
    <ToastContext.Provider value={{ toast }}>
      {children}
      {active && (
        <Toast key={active.id} type={active.type} message={active.message} onClose={handleClose} />
      )}
    </ToastContext.Provider>
  );
}

export function useToast(): ToastContextValue {
  return useContext(ToastContext);
}
