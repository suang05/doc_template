'use client';

import { useEffect, useState } from 'react';
import { Button } from '@/components/ui/Button';
import { Input } from '@/components/ui/Input';
import { Modal } from '@/components/ui/Modal';
import { useToast } from '@/components/ui/Toast';
import { ApiError, extractErrorMessage } from '@/lib/api/client';
import { toFieldErrorMap } from '@/utils/zod';
import { useManagementTenantDetail, useManagementTenantMutations } from '../hooks/useManagement';
import { tenantQuotaFormSchema } from '../schemas/management.schema';

interface TenantConfigModalProps {
  tenantId: string | null;
  onClose: () => void;
}

export function TenantConfigModal({ tenantId, onClose }: TenantConfigModalProps) {
  const { toast } = useToast();
  const detailQuery = useManagementTenantDetail(tenantId);
  const { updateTenant, updateQuotas } = useManagementTenantMutations();

  const [tab, setTab] = useState<'general' | 'quota'>('general');
  const [name, setName] = useState('');
  const [webhookCallbackUrl, setWebhookCallbackUrl] = useState('');
  const [webhookHmacSecret, setWebhookHmacSecret] = useState('');
  const [webhookEnabled, setWebhookEnabled] = useState(false);
  const [clearWebhook, setClearWebhook] = useState(false);
  const [egressCidrs, setEgressCidrs] = useState('');
  const [quotaValues, setQuotaValues] = useState({
    maxTemplatesPerTenant: '100',
    maxDocumentsPerMonth: '10000',
    maxBatchItems: '500',
    maxStorageMb: '5120',
    retentionDays: '365',
  });
  const [errors, setErrors] = useState<Record<string, string>>({});

  useEffect(() => {
    const t = detailQuery.data?.data;
    if (!t) return;
    setName(t.name);
    setWebhookCallbackUrl(t.webhookConfig?.callbackUrl ?? '');
    setWebhookHmacSecret('');
    setWebhookEnabled(Boolean(t.webhookConfig?.isEnabled));
    setClearWebhook(false);
    setEgressCidrs((t.allowedEgressCidrs ?? []).join('\n'));
    if (t.quota) {
      setQuotaValues({
        maxTemplatesPerTenant: String(t.quota.maxTemplatesPerTenant ?? 100),
        maxDocumentsPerMonth: String(t.quota.maxDocumentsPerMonth ?? 10000),
        maxBatchItems: String(t.quota.maxBatchItems ?? 500),
        maxStorageMb: String(t.quota.maxStorageMb ?? 5120),
        retentionDays: String(t.quota.retentionDays ?? 365),
      });
    }
    setErrors({});
  }, [detailQuery.data]);

  const buildGeneralPayload = () => {
    const cidrs = egressCidrs
      .split(/\r?\n|,/)
      .map((s) => s.trim())
      .filter(Boolean);
    return {
      name: name.trim(),
      webhookCallbackUrl: clearWebhook ? null : webhookCallbackUrl.trim() || null,
      webhookHmacSecret: clearWebhook ? null : webhookHmacSecret.trim() || null,
      webhookEnabled: clearWebhook ? false : webhookEnabled,
      clearWebhook,
      allowedEgressCidrs: cidrs,
    };
  };

  const handleSaveGeneral = async () => {
    if (!tenantId) return;
    setErrors({});
    try {
      await updateTenant.mutateAsync({ id: tenantId, body: buildGeneralPayload() });
      toast('บันทึกการตั้งค่าองค์กรสำเร็จ', 'success');
      onClose();
    } catch (err) {
      if (err instanceof ApiError && Object.keys(err.fieldErrors).length > 0) {
        setErrors(err.fieldErrors);
      }
      toast(extractErrorMessage(err, 'บันทึกไม่สำเร็จ'), 'error');
    }
  };

  const handleSaveQuota = async () => {
    if (!tenantId) return;
    setErrors({});
    const parsed = tenantQuotaFormSchema.safeParse(quotaValues);
    if (!parsed.success) {
      setErrors(toFieldErrorMap(parsed.error));
      return;
    }
    try {
      await updateQuotas.mutateAsync({ id: tenantId, body: parsed.data });
      toast('อัปเดตโควตาองค์กรสำเร็จ', 'success');
      onClose();
    } catch (err) {
      toast(extractErrorMessage(err, 'อัปเดตโควตาไม่สำเร็จ'), 'error');
    }
  };

  const isSaving = updateTenant.isPending || updateQuotas.isPending;

  return (
    <Modal
      isOpen={Boolean(tenantId)}
      onClose={onClose}
      title={`ตั้งค่าองค์กร: ${detailQuery.data?.data?.slug ?? ''}`}
      maxWidth="lg"
      footer={
        <>
          <Button variant="ghost" size="sm" onClick={onClose}>
            ยกเลิก
          </Button>
          <Button
            size="sm"
            loading={isSaving}
            onClick={() => void (tab === 'general' ? handleSaveGeneral() : handleSaveQuota())}
          >
            บันทึก
          </Button>
        </>
      }
    >
      <div className="flex gap-2 border-b border-border pb-2 mb-3">
        <button
          type="button"
          onClick={() => setTab('general')}
          className={`px-2.5 py-1 rounded-sm text-xs font-medium cursor-pointer ${
            tab === 'general' ? 'bg-primaryLight text-primaryDark' : 'text-textMuted'
          }`}
        >
          ข้อมูลทั่วไป / Webhook / Egress
        </button>
        <button
          type="button"
          onClick={() => setTab('quota')}
          className={`px-2.5 py-1 rounded-sm text-xs font-medium cursor-pointer ${
            tab === 'quota' ? 'bg-primaryLight text-primaryDark' : 'text-textMuted'
          }`}
        >
          โควตาการใช้งาน (Quotas)
        </button>
      </div>

      {tab === 'general' ? (
        <div className="space-y-3">
          <Input
            label="ชื่อองค์กร"
            value={name}
            onChange={(e) => setName(e.target.value)}
            error={errors.name}
          />
          <Input
            label="Webhook Callback URL"
            placeholder="https://hooks.example.com/smk-doc"
            value={webhookCallbackUrl}
            disabled={clearWebhook}
            onChange={(e) => setWebhookCallbackUrl(e.target.value)}
            error={errors.webhookCallbackUrl}
          />
          <Input
            label="Webhook HMAC Secret (เว้นว่างเพื่อคงค่าเดิม)"
            type="password"
            placeholder="เว้นว่างหากไม่ต้องการหมุนกุญแจใหม่"
            value={webhookHmacSecret}
            disabled={clearWebhook}
            onChange={(e) => setWebhookHmacSecret(e.target.value)}
          />
          <div className="flex items-center gap-4">
            <label className="flex items-center gap-1.5 text-xs text-textPrimary cursor-pointer">
              <input
                type="checkbox"
                checked={webhookEnabled}
                disabled={clearWebhook}
                onChange={(e) => setWebhookEnabled(e.target.checked)}
              />
              เปิดใช้งาน Webhook
            </label>
            <label className="flex items-center gap-1.5 text-xs text-red-600 cursor-pointer">
              <input
                type="checkbox"
                checked={clearWebhook}
                onChange={(e) => setClearWebhook(e.target.checked)}
              />
              ล้างการตั้งค่า Webhook
            </label>
          </div>
          <div className="space-y-1">
            <label
              htmlFor="tenant-egress-cidrs"
              className="block text-xs font-medium text-textSecondary"
            >
              Allowed Egress CIDRs (บรรทัดละ 1 CIDR สำหรับ Database/Webhook)
            </label>
            <textarea
              id="tenant-egress-cidrs"
              rows={3}
              value={egressCidrs}
              onChange={(e) => setEgressCidrs(e.target.value)}
              placeholder="10.20.0.0/16"
              className="w-full p-2 rounded-sm border border-border bg-surface text-xs font-mono text-textPrimary focus:outline-none focus:border-primary"
            />
          </div>
        </div>
      ) : (
        <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
          <Input
            label="Max Templates / Tenant"
            type="number"
            value={quotaValues.maxTemplatesPerTenant}
            onChange={(e) =>
              setQuotaValues((v) => ({ ...v, maxTemplatesPerTenant: e.target.value }))
            }
            error={errors.maxTemplatesPerTenant}
          />
          <Input
            label="Max Documents / Month"
            type="number"
            value={quotaValues.maxDocumentsPerMonth}
            onChange={(e) =>
              setQuotaValues((v) => ({ ...v, maxDocumentsPerMonth: e.target.value }))
            }
            error={errors.maxDocumentsPerMonth}
          />
          <Input
            label="Max Batch Items (1..500)"
            type="number"
            value={quotaValues.maxBatchItems}
            onChange={(e) => setQuotaValues((v) => ({ ...v, maxBatchItems: e.target.value }))}
            error={errors.maxBatchItems}
          />
          <Input
            label="Max Storage (MB)"
            type="number"
            value={quotaValues.maxStorageMb}
            onChange={(e) => setQuotaValues((v) => ({ ...v, maxStorageMb: e.target.value }))}
            error={errors.maxStorageMb}
          />
          <Input
            label="Retention (Days)"
            type="number"
            value={quotaValues.retentionDays}
            onChange={(e) => setQuotaValues((v) => ({ ...v, retentionDays: e.target.value }))}
            error={errors.retentionDays}
          />
        </div>
      )}
    </Modal>
  );
}
