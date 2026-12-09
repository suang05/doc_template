import { ChevronLeft, ChevronRight } from 'lucide-react';
import type React from 'react';
import { Button } from './Button';

export interface PaginationProps {
  page?: number;
  currentPage?: number;
  totalPages?: number;
  total?: number;
  totalItems?: number;
  limit?: number;
  onPageChange: (page: number) => void;
}

export const Pagination: React.FC<PaginationProps> = ({
  page,
  currentPage,
  totalPages: explicitTotalPages,
  total,
  totalItems,
  limit = 20,
  onPageChange,
}) => {
  const activePage = page ?? currentPage ?? 1;
  const resolvedTotal = total ?? totalItems ?? 0;
  const safeLimit = limit > 0 ? limit : 1;
  const resolvedTotalPages = explicitTotalPages ?? (Math.ceil(resolvedTotal / safeLimit) || 1);

  return (
    <div className="flex items-center justify-between px-3 py-2 bg-surface border border-border rounded-sm text-xs text-textSecondary">
      <div className="text-[11px] text-textMuted">
        ทั้งหมด <span className="font-semibold text-textPrimary">{resolvedTotal}</span> รายการ
      </div>

      <div className="flex items-center gap-1.5">
        <span className="text-[11px] text-textMuted mr-2">
          หน้า {activePage} จาก {resolvedTotalPages}
        </span>

        <Button
          variant="secondary"
          size="sm"
          disabled={activePage <= 1}
          onClick={() => onPageChange(activePage - 1)}
          icon={ChevronLeft}
        >
          ก่อนหน้า
        </Button>

        <Button
          variant="secondary"
          size="sm"
          disabled={activePage >= resolvedTotalPages}
          onClick={() => onPageChange(activePage + 1)}
          icon={ChevronRight}
          iconPosition="right"
        >
          ถัดไป
        </Button>
      </div>
    </div>
  );
};
