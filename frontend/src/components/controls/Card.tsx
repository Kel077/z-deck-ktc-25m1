import type { ReactNode } from 'react';

/** macOS System Settings style grouped inset card. Direct children get inset hairline separators. */
export function Card({ title, caption, right, tone, className = '', children }: {
  title?: string; caption?: string; right?: ReactNode; tone?: 'warn'; className?: string; children: ReactNode;
}) {
  return <section className={'zd-card ' + (tone ? 'tone-' + tone + ' ' : '') + className}>
    {(title || right) && <header className="zd-card-head">
      <div className="zd-card-heading">{title && <h3>{title}</h3>}{caption && <span>{caption}</span>}</div>
      {right && <div className="zd-card-right">{right}</div>}
    </header>}
    <div className="zd-card-body">{children}</div>
  </section>;
}
