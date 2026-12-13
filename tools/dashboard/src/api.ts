// Talking to `stangent dashboard` (src/Stangent.Dashboard). A write is a POST with JSON and the X-Stangent header: the
// server refuses any other (D705), so a page on another site can't make one.

export class ApiError extends Error {
  constructor(message: string, readonly code: string | null, readonly details: string[]) {
    super(message);
  }
}

async function read<T>(res: Response): Promise<T> {
  const body = await res.json().catch(() => null);
  if (!res.ok) throw new ApiError(body?.error?.message ?? `The server answered ${res.status}.`, body?.error?.code ?? null, body?.error?.details ?? []);
  return body as T;
}

export async function getJson<T>(url: string): Promise<T> {
  return read<T>(await fetch(url));
}

export async function postJson<T>(url: string, body: unknown = {}): Promise<T> {
  return read<T>(await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-Stangent': 'dashboard' },
    body: JSON.stringify(body),
  }));
}
