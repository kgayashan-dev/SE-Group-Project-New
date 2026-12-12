// Provides the reusable button interface used across the frontend.
import * as React from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { Loader2 } from "lucide-react";
import { cn } from "@/lib/utils";

const buttonVariants = cva(
  "inline-flex items-center justify-center gap-1.5 whitespace-nowrap rounded-lg text-xs font-semibold transition-colors cursor-pointer select-none focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--color-primary-ring)] focus-visible:ring-offset-1 disabled:pointer-events-none disabled:opacity-50 disabled:cursor-not-allowed active:translate-y-px [&_svg]:pointer-events-none [&_svg]:size-3.5 [&_svg]:shrink-0",
  {
    variants: {
      variant: {
        default:
          "bg-[var(--color-primary)] text-[var(--color-text-inverse)] shadow-xs hover:bg-[var(--color-primary-hover)] active:bg-[var(--color-primary-active)]",
        secondary:
          "bg-slate-100 text-[var(--color-text-primary)] border border-[var(--color-border)] shadow-2xs hover:bg-slate-200/80 active:bg-slate-200",
        outline:
          "border border-[var(--color-border-strong)] bg-[var(--color-bg-surface)] text-[var(--color-text-secondary)] shadow-2xs hover:bg-slate-50 hover:text-[var(--color-text-primary)] hover:border-slate-400",
        destructive:
          "bg-[var(--color-danger)] text-[var(--color-text-inverse)] shadow-xs hover:bg-[var(--color-danger-hover)]",
        success:
          "bg-[var(--color-success)] text-[var(--color-text-inverse)] shadow-xs hover:bg-[var(--color-success-hover)]",
        warning:
          "bg-[var(--color-warning)] text-[var(--color-text-inverse)] shadow-xs hover:bg-[var(--color-warning-hover)]",
        ghost:
          "text-[var(--color-text-secondary)] hover:bg-slate-100 hover:text-[var(--color-text-primary)]",
        link:
          "text-[var(--color-primary)] underline-offset-4 hover:underline px-0 py-0 h-auto font-medium",
      },
      size: {
        xs: "h-7 rounded-md px-2.5 py-1 text-[11px] gap-1 [&_svg]:size-3",
        sm: "h-8 rounded-md px-3 py-1.5 text-[11.5px]",
        default: "h-9 px-3.5 py-2 text-xs",
        lg: "h-10 rounded-lg px-5 text-sm",
        icon: "h-8 w-8 p-0",
      },
    },
    defaultVariants: {
      variant: "default",
      size: "default",
    },
  }
);

export interface ButtonProps
  extends React.ButtonHTMLAttributes<HTMLButtonElement>,
    VariantProps<typeof buttonVariants> {
  asChild?: boolean;
  loading?: boolean;
}

const Button = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, variant, size, loading = false, disabled, children, ...props }, ref) => {
    return (
      <button
        className={cn(buttonVariants({ variant, size, className }))}
        ref={ref}
        disabled={disabled || loading}
        aria-busy={loading || undefined}
        {...props}
      >
        {loading && <Loader2 className="animate-spin" aria-hidden="true" />}
        {children}
      </button>
    );
  }
);
Button.displayName = "Button";

export const PrimaryButton = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, ...props }, ref) => (
    <Button ref={ref} variant="default" className={className} {...props} />
  )
);
PrimaryButton.displayName = "PrimaryButton";

export const SecondaryButton = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, ...props }, ref) => (
    <Button ref={ref} variant="outline" className={className} {...props} />
  )
);
SecondaryButton.displayName = "SecondaryButton";

export const OutlineButton = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, ...props }, ref) => (
    <Button ref={ref} variant="outline" className={className} {...props} />
  )
);
OutlineButton.displayName = "OutlineButton";

export const DangerButton = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, ...props }, ref) => (
    <Button ref={ref} variant="destructive" className={className} {...props} />
  )
);
DangerButton.displayName = "DangerButton";

export const SuccessButton = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, ...props }, ref) => (
    <Button ref={ref} variant="success" className={className} {...props} />
  )
);
SuccessButton.displayName = "SuccessButton";

export const WarningButton = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, ...props }, ref) => (
    <Button ref={ref} variant="warning" className={className} {...props} />
  )
);
WarningButton.displayName = "WarningButton";

export const GhostButton = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, ...props }, ref) => (
    <Button ref={ref} variant="ghost" className={className} {...props} />
  )
);
GhostButton.displayName = "GhostButton";

export const TextButton = React.forwardRef<HTMLButtonElement, ButtonProps>(
  ({ className, ...props }, ref) => (
    <Button ref={ref} variant="link" className={className} {...props} />
  )
);
TextButton.displayName = "TextButton";

export { Button, buttonVariants };
