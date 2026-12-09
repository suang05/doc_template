import type { Metadata } from 'next';
import { Inter, Sarabun } from 'next/font/google';
import type React from 'react';
import './globals.css';

const sarabun = Sarabun({
  subsets: ['thai', 'latin'],
  weight: ['300', '400', '500', '600', '700'],
  variable: '--font-sarabun',
  display: 'swap',
});

const inter = Inter({
  subsets: ['latin'],
  weight: ['400', '500', '600', '700'],
  variable: '--font-inter',
  display: 'swap',
});

export const metadata: Metadata = {
  title: 'SMK Document Platform v2 — SAMMAKORN',
  description: 'Enterprise Document Generation Microservice & Support Console',
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="th" className={`${sarabun.variable} ${inter.variable}`}>
      <body>{children}</body>
    </html>
  );
}
