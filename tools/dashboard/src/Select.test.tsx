// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { Select } from './Select';

afterEach(cleanup);
const choices = [{ value: '', label: 'Not set' }, { value: 'critical', label: 'Critical' }, { value: 'important', label: 'Important' }, { value: 'not-needed', label: 'Not needed' }];
const at = (b: HTMLElement) => document.getElementById(b.getAttribute('aria-activedescendant') ?? '')?.textContent;

it('works from the keyboard as the browser\'s own does (D786)', () => {
  const onPick = vi.fn();
  render(<Select says="Priority" value="critical" choices={choices} onPick={onPick} />);
  const b = screen.getByRole('combobox', { name: 'Priority' });
  const key = (k: string) => fireEvent.keyDown(b, { key: k });
  key('ArrowDown');
  expect(at(b)).toBe('Critical');   // opens on what is chosen
  key('ArrowDown'); expect(at(b)).toBe('Important');
  key('End'); key('ArrowDown'); expect(at(b)).toBe('Not needed');
  key('Home'); expect(at(b)).toBe('Not set');
  key('i'); expect(at(b)).toBe('Important');
  key('Escape');
  expect(screen.queryByRole('listbox')).toBeNull();
  expect(onPick).not.toHaveBeenCalled();
  key('ArrowUp'); key('End'); key('Enter');
  expect(onPick).toHaveBeenCalledExactlyOnceWith('not-needed');
  expect(screen.queryByRole('listbox')).toBeNull();
});

it('closes on a press elsewhere, and choosing what is chosen changes nothing', () => {
  const onPick = vi.fn();
  render(<Select says="Priority" value="critical" choices={choices} onPick={onPick} />);
  const b = screen.getByRole('combobox');
  fireEvent.click(b);
  fireEvent.mouseDown(document.body);
  expect(screen.queryByRole('listbox')).toBeNull();
  fireEvent.click(b);
  fireEvent.click(screen.getByRole('option', { name: 'Critical' }));
  expect(onPick).not.toHaveBeenCalled();
});
