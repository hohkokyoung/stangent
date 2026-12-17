const short = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });

/** A date as every page writes it (D785): "18 Nov 2026". Takes a day (`2026-11-18`) or a moment. */
export const dayOf = (on: string) => short.format(new Date(on.length === 10 ? `${on}T00:00:00Z` : on));

/** Things in one sentence: "a, b and c". */
export const listed = (parts: string[]) => (parts.length < 2 ? parts.join('') : `${parts.slice(0, -1).join(', ')} and ${parts.at(-1)}`);

/** Git can't name who answers on this computer: the same words wherever Save can't go on, and the server's. */
export const noGitName = { says: "Git doesn't know your name on this computer, so a save couldn't say who answered.", command: 'git config --global user.name "Your Name"' };
