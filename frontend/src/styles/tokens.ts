// Central design tokens for colors, surfaces, borders, text, and semantic states.
// Mirrors the CSS custom properties defined in src/app/globals.css.

export const COLOR_TOKENS = {
  brand: {
    primary: "var(--color-primary)",
    primaryHover: "var(--color-primary-hover)",
    primaryActive: "var(--color-primary-active)",
    primarySoft: "var(--color-primary-soft)",
    primaryRing: "var(--color-primary-ring)",
  },
  surface: {
    canvas: "var(--color-bg-canvas)",
    muted: "var(--color-bg-muted)",
    card: "var(--color-bg-surface)",
    header: "var(--color-bg-header)",
  },
  text: {
    primary: "var(--color-text-primary)",
    secondary: "var(--color-text-secondary)",
    muted: "var(--color-text-muted)",
    inverse: "var(--color-text-inverse)",
  },
  border: {
    default: "var(--color-border)",
    strong: "var(--color-border-strong)",
  },
  status: {
    success: "var(--color-success)",
    successSoft: "var(--color-success-soft)",
    successBorder: "var(--color-success-border)",
    warning: "var(--color-warning)",
    warningSoft: "var(--color-warning-soft)",
    warningBorder: "var(--color-warning-border)",
    danger: "var(--color-danger)",
    dangerSoft: "var(--color-danger-soft)",
    dangerBorder: "var(--color-danger-border)",
    info: "var(--color-info)",
    infoSoft: "var(--color-info-soft)",
    infoBorder: "var(--color-info-border)",
  },
} as const;
