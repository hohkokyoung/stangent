import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { ChevronDown } from './icons';

export type Choice<T extends string> = {
  value: T; label: string;
  /** On the button, where there is less room. */
  short?: string;
  /** How many things it leaves, on a menu that narrows a list. */
  count?: number;
  /** The heading it stands under in the menu. */
  group?: string;
};

/**
 * D786: the one drop-down: every choice on a page opens this menu, drawn by the page, so it looks the same in every browser (the
 * browser's own list can't be styled in all of them). The keyboard works as on a native one: arrows, Home, End, a letter, Enter, Escape.
 */
export function Select<T extends string>({ id, says, value, choices, onPick, disabled = false, prefix, look = 'box', hint, icon }: {
  id?: string; /** Its name for a screen reader; none when a label points at its id. */ says?: string;
  value: T; choices: Choice<T>[]; onPick: (value: T) => void; disabled?: boolean;
  /** A quiet word before the value: "Show". */ prefix?: string;
  /** `box`: the button. `row`: smaller, in a table. `flag`: an icon until something is chosen, `hint` saying what it is for. */
  look?: 'box' | 'row' | 'flag'; hint?: string; icon?: ReactNode;
}) {
  const [open, setOpen] = useState(false);
  const [at, setAt] = useState(0);
  const button = useRef<HTMLButtonElement>(null);
  const menu = useRef<HTMLDivElement>(null);
  const typed = useRef({ text: '', when: 0 });
  const auto = useRef(`select-${Math.random().toString(36).slice(2)}`);
  const base = id ?? auto.current;
  const chosen = choices.find((c) => c.value === value);

  const show = () => { setAt(Math.max(0, choices.findIndex((c) => c.value === value))); setOpen(true); };
  const pick = (c: Choice<T>) => { setOpen(false); button.current?.focus(); if (c.value !== value) onPick(c.value); };

  // Placed on the screen itself, so no box around it can cut it off: under its button, above when there is no room, never past an edge.
  useLayoutEffect(() => {
    if (!open) return;
    const place = () => {
      const m = menu.current, b = button.current;
      if (!m || !b) return;
      const whole = b.closest('.find');
      const box = (whole ?? b).getBoundingClientRect();
      m.style.minWidth = whole ? `${box.width}px` : `max(13em, ${box.width}px)`;
      const { width, height } = m.getBoundingClientRect();
      const below = box.bottom + 4, above = box.top - 4 - height;
      m.style.top = `${below + height > innerHeight - 8 && above >= 8 ? above : below}px`;
      // A button at the page's right has its menu end where it does, so the menu never sticks out past the column.
      const left = (box.left + box.right) / 2 > innerWidth * 0.66 ? box.right - width : box.left;
      m.style.left = `${Math.max(8, Math.min(left, innerWidth - 8 - width))}px`;
    };
    place();
    menu.current?.querySelector('.menu-item.at')?.scrollIntoView?.({ block: 'center' });
    addEventListener('scroll', place, true);
    addEventListener('resize', place);
    return () => { removeEventListener('scroll', place, true); removeEventListener('resize', place); };
  }, [open]);
  useEffect(() => {
    if (!open) return;
    const close = (e: MouseEvent) => { if (!button.current?.contains(e.target as Node) && !menu.current?.contains(e.target as Node)) setOpen(false); };
    addEventListener('mousedown', close);
    return () => removeEventListener('mousedown', close);
  }, [open]);

  const move = (to: number) => {
    const n = Math.max(0, Math.min(choices.length - 1, to));
    setAt(n);
    document.getElementById(`${base}-${n}`)?.scrollIntoView?.({ block: 'nearest' });
  };
  const onKey = (e: KeyboardEvent) => {
    if (e.metaKey || e.ctrlKey || e.altKey) return;
    const letter = e.key.length === 1 && e.key !== ' ';
    if (!open) {
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); show(); }
      return;
    }
    if (e.key === 'Tab') return setOpen(false);
    if (!letter && !['ArrowDown', 'ArrowUp', 'Home', 'End', 'Enter', ' ', 'Escape'].includes(e.key)) return;
    e.preventDefault();
    if (e.key === 'Escape') setOpen(false);
    else if (e.key === 'ArrowDown') move(at + 1);
    else if (e.key === 'ArrowUp') move(at - 1);
    else if (e.key === 'Home') move(0);
    else if (e.key === 'End') move(choices.length - 1);
    else if (letter) {
      typed.current = { text: (e.timeStamp - typed.current.when < 700 ? typed.current.text : '') + e.key.toLowerCase(), when: e.timeStamp };
      const to = choices.findIndex((c) => c.label.toLowerCase().startsWith(typed.current.text));
      if (to >= 0) move(to);
    } else if (choices[at]) pick(choices[at]);
  };

  return (
    <span className="select">
      <button type="button" role="combobox" id={id} ref={button} value={value} disabled={disabled} aria-label={says} aria-haspopup="listbox" aria-expanded={open}
        aria-controls={open ? `${base}-menu` : undefined} aria-activedescendant={open ? `${base}-${at}` : undefined}
        className={look === 'flag' ? 'icon-button flag-select' : look === 'row' ? 'row-select' : 'button button-secondary show-button'}
        data-says={look === 'flag' && !open ? hint : undefined} onClick={() => (open ? setOpen(false) : show())} onKeyDown={onKey}
        onBlur={(e) => { if (!menu.current?.contains(e.relatedTarget)) setOpen(false); }}>
        {look === 'flag' ? icon : (
          <>
            <span className="select-value">{prefix && <><span className="show-label">{prefix}</span>{' '}</>}{chosen?.short ?? chosen?.label}</span>
            <ChevronDown className={open ? 'chevron-down open' : 'chevron-down'} />
          </>
        )}
      </button>
      {open && (
        // A press on the menu keeps the focus on the button, which holds the keyboard.
        <div className="menu" id={`${base}-menu`} ref={menu} role="listbox" aria-label={says} onMouseDown={(e) => e.preventDefault()}>
          {choices.map((c, i) => (
            <div key={c.value} role="presentation">
              {c.group && c.group !== choices[i - 1]?.group && <p className="menu-group">{c.group}</p>}
              <div id={`${base}-${i}`} role="option" aria-selected={c.value === value} data-value={c.value} className={i === at ? 'menu-item at' : 'menu-item'}
                onMouseMove={() => { if (i !== at) setAt(i); }} onClick={() => pick(c)}>
                <span>{c.label}</span>{c.count !== undefined && <span className="menu-count">{c.count}</span>}
              </div>
            </div>
          ))}
        </div>
      )}
    </span>
  );
}
