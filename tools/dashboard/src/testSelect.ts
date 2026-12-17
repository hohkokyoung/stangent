import { fireEvent } from '@testing-library/react';

// For the page tests: what a PM does with a drop-down (Select.tsx), by what each choice stands for.
const opened = (button: HTMLElement) => {
  if (button.getAttribute('aria-expanded') !== 'true') fireEvent.click(button);
  return [...document.getElementById(button.getAttribute('aria-controls')!)!.querySelectorAll<HTMLElement>('[role="option"]')];
};
export const pick = (button: HTMLElement, value: string) => fireEvent.click(opened(button).find((o) => o.dataset.value === value)!);
/** The choices' words, read and the menu closed again. */
export const choicesOf = (button: HTMLElement) => { const all = opened(button).map((o) => o.textContent); fireEvent.click(button); return all; };
