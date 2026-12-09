import type { LucideIcon } from 'lucide-react';
import type React from 'react';

export interface PageHeaderProps {
  title: string;
  description?: string;
  icon?: LucideIcon;
  iconColor?: 'indigo' | 'sky' | 'emerald' | 'amber' | 'slate';
  rightSlot?: React.ReactNode;
  actions?: React.ReactNode;
}

export const PageHeader: React.FC<PageHeaderProps> = ({
  title,
  description,
  icon: Icon,
  iconColor = 'indigo',
  rightSlot,
  actions,
}) => {
  const colorMap = {
    indigo: 'bg-indigo-50 text-indigo-600 border-indigo-200',
    sky: 'bg-sky-50 text-sky-600 border-sky-200',
    emerald: 'bg-emerald-50 text-emerald-600 border-emerald-200',
    amber: 'bg-amber-50 text-amber-600 border-amber-200',
    slate: 'bg-slate-50 text-slate-600 border-slate-200',
  };

  const slot = actions ?? rightSlot;

  return (
    <div className="bg-surface border border-border rounded-sm p-4 flex items-center justify-between gap-3">
      <div className="flex items-center gap-2.5 min-w-0">
        {Icon && (
          <div
            className={`w-8 h-8 rounded-sm flex items-center justify-center border shrink-0 ${colorMap[iconColor]}`}
          >
            <Icon className="w-4 h-4" />
          </div>
        )}
        <div className="min-w-0">
          <h2 className="text-xs font-bold text-textPrimary truncate">{title}</h2>
          {description && <p className="text-[11px] text-textMuted">{description}</p>}
        </div>
      </div>

      {slot && <div className="flex items-center gap-2 shrink-0">{slot}</div>}
    </div>
  );
};
