import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { Status, statusKind } from './Status';

afterEach(cleanup);

describe('a status (D808)', () => {
  it('looks like what its word means, so the worst never reads as calm', () => {
    expect(['Needs your ruling', 'To decide'].map(statusKind)).toEqual(['waits', 'waits']);
    expect(['None', 'Very low', 'Not tested', 'Not handled'].map(statusKind)).toEqual(Array(4).fill('problem'));
    expect(['Low', 'Medium', 'High'].map(statusKind)).toEqual(['weak', 'neutral', 'done']);
    // Words still owed and words already taken out are not the same colour.
    expect(['FSD still to change', 'Taken out of the FSD'].map(statusKind)).toEqual(['write', 'neutral']);
  });

  it('says what the word is about where no column does, and takes its look from the word alone', () => {
    render(<Status word="Low" before="Tests: " />);
    expect(screen.getByText('Tests: Low').className).toBe('status status-weak');
  });
});
