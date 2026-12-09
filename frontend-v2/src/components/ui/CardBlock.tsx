import type React from 'react';
import { type DocumentCategory, tokens } from '@/tokens';

export interface CardBlockProps extends Omit<React.HTMLAttributes<HTMLDivElement>, 'title'> {
  title?: React.ReactNode;
  action?: React.ReactNode;
  category?: DocumentCategory;
  hoverable?: boolean;
}

export const CardBlock: React.FC<CardBlockProps> = ({
  children,
  title,
  action,
  category,
  hoverable = false,
  className = '',
  ...props
}) => {
  const accentColor =
    category && tokens.categories[category] ? tokens.categories[category].primary : undefined;

  return (
    <div
      className={`relative bg-surface rounded-sm border border-border transition-all duration-150 ${
        hoverable ? 'hover:border-slate-300 hover:shadow-sm' : ''
      } ${className}`}
      {...props}
    >
      {accentColor && (
        <div
          className="h-1 w-full shrink-0 rounded-t-[1px]"
          style={{ backgroundColor: accentColor }}
        />
      )}
      {title ? (
        <>
          <div className="px-4 py-2.5 border-b border-border bg-surfaceSubtle/60 flex items-center justify-between gap-2">
            <h3 className="text-xs font-semibold text-textPrimary">{title}</h3>
            {action && <div className="shrink-0">{action}</div>}
          </div>
          <div className="p-4">{children}</div>
        </>
      ) : (
        children
      )}
    </div>
  );
};
