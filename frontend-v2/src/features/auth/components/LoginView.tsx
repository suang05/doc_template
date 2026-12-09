'use client';

import { Eye, EyeOff, FileText } from 'lucide-react';
import { useSearchParams } from 'next/navigation';
import type React from 'react';
import { useId, useState } from 'react';
import { Button } from '@/components/ui/Button';
import { Input } from '@/components/ui/Input';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import { toFieldErrorMap } from '@/utils/zod';
import { useAuth } from '../hooks/useAuth';
import { loginRequestSchema } from '../schemas/auth.schema';

export function LoginView() {
  const { login } = useAuth();
  const searchParams = useSearchParams();
  const passwordId = useId();
  const isExpired = searchParams.get('expired') === 'true';

  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [errors, setErrors] = useState<{ email?: string; password?: string; general?: string }>({});
  const [isLoading, setIsLoading] = useState(false);

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    setErrors({});

    const parsed = loginRequestSchema.safeParse({ email, password });
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return;
    }

    setIsLoading(true);
    try {
      await login(parsed.data);
    } catch (err: unknown) {
      const msg = extractErrorMessage(err, 'เข้าสู่ระบบไม่สำเร็จ');
      if (err instanceof ApiError && err.status === 401) {
        setErrors({ general: 'อีเมลหรือรหัสผ่านไม่ถูกต้อง' });
      } else {
        setErrors({ general: msg });
      }
    } finally {
      setIsLoading(false);
    }
  }

  return (
    <div className="min-h-screen bg-canvas flex items-center justify-center px-4">
      <div className="w-full max-w-sm">
        <div className="text-center mb-8">
          <div className="inline-flex items-center justify-center w-11 h-11 rounded-md bg-primary mb-3">
            <FileText className="w-5 h-5 text-white" />
          </div>
          <h1 className="text-base font-semibold text-textPrimary">SMK Document Server</h1>
          <p className="text-xs text-textMuted mt-0.5">เข้าสู่ระบบ Support Portal v2</p>
        </div>

        <div className="bg-surface border border-border rounded-md p-6 space-y-4">
          {isExpired && !errors.general && (
            <div className="bg-amber-50 border border-amber-200 rounded-sm px-3 py-2">
              <p className="text-xs text-amber-800">Session หมดอายุแล้ว กรุณาเข้าสู่ระบบใหม่อีกครั้ง</p>
            </div>
          )}

          {errors.general && (
            <div className="bg-red-50 border border-red-200 rounded-sm px-3 py-2">
              <p className="text-xs text-red-700">{errors.general}</p>
            </div>
          )}

          <form onSubmit={handleSubmit} className="space-y-4" noValidate>
            <Input
              label="อีเมล"
              type="email"
              placeholder="admin@sammakorn.co.th"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              error={errors.email}
              autoComplete="email"
            />

            <div className="space-y-1">
              <label htmlFor={passwordId} className="block text-xs font-medium text-textSecondary">
                รหัสผ่าน
              </label>
              <div className="relative flex items-center">
                <input
                  id={passwordId}
                  type={showPassword ? 'text' : 'password'}
                  placeholder="••••••••"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  autoComplete="current-password"
                  className={`w-full h-8 px-2.5 pr-8 rounded-sm bg-surface border text-xs text-textPrimary placeholder:text-textMuted transition-colors focus:outline-none focus:border-primary focus:ring-1 focus:ring-primary ${
                    errors.password
                      ? 'border-red-500 focus:border-red-500 focus:ring-red-500'
                      : 'border-border'
                  }`}
                />
                <button
                  type="button"
                  onClick={() => setShowPassword((v) => !v)}
                  className="absolute right-2.5 text-textMuted hover:text-textSecondary transition-colors"
                  tabIndex={-1}
                  aria-label={showPassword ? 'ซ่อนรหัสผ่าน' : 'แสดงรหัสผ่าน'}
                >
                  {showPassword ? (
                    <EyeOff className="w-3.5 h-3.5" />
                  ) : (
                    <Eye className="w-3.5 h-3.5" />
                  )}
                </button>
              </div>
              {errors.password && (
                <p className="text-[11px] text-red-600 leading-none">{errors.password}</p>
              )}
            </div>

            <Button type="submit" className="w-full" loading={isLoading}>
              เข้าสู่ระบบ
            </Button>
          </form>
        </div>

        <p className="text-center text-[11px] text-textMuted mt-4">
          Sammakorn Document Platform v2
        </p>
      </div>
    </div>
  );
}
