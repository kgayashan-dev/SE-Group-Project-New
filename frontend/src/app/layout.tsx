// Defines the layout frontend behavior used by this application.
import type { Metadata } from "next";
import { GeistSans } from "geist/font/sans";
import { GeistMono } from "geist/font/mono";
import "./globals.css";
import { AppToastProvider } from "@/Contexts/ToastContext";

export const metadata: Metadata = {
  title: "HR and Payroll Suite",
  description: "HR and Payroll Management System",
};

// Renders the root layout interface and coordinates its data and user interactions.
export default function RootLayout({
  children,
}: {
  children: React.ReactNode;
}) {
  return (
    <html
      lang="en"
      suppressHydrationWarning
      className={`h-full antialiased ${GeistSans.variable} ${GeistMono.variable}`}
    >
      <body className={`min-h-full bg-slate-50 text-slate-900 font-geist ${GeistSans.className}`}>
        <AppToastProvider>{children}</AppToastProvider>
      </body>
    </html>
  );
}
