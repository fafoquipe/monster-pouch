// One deadline covers headers AND streaming response. Fixed URLs live in callers.
export async function fetchJson(url, options = {}, { fetchImpl = fetch, timeoutMs = 5000, maxBytes = 65536 } = {}) {
  const controller = new AbortController();
  let timer;
  const operation = (async () => {
    // workerd rejects redirect:"error" before sending the request. Never
    // follow a redirect, even for public JWKS. Reject all 3xx via !ok below.
    const response = await fetchImpl(url, { ...options, redirect: 'manual', signal: controller.signal });
    if (!response.ok) { await response.body?.cancel().catch(() => {}); throw new Error('upstream_unavailable'); }
    const reader = response.body?.getReader();
    if (!reader) throw new Error('upstream_unavailable');
    const chunks = []; let bytes = 0;
    try {
      while (true) {
        const { value, done } = await reader.read(); if (done) break;
        bytes += value.length; if (bytes > maxBytes) throw new Error('upstream_unavailable');
        chunks.push(value);
      }
      return JSON.parse(Buffer.concat(chunks).toString('utf8'));
    } finally { await reader.cancel().catch(() => {}); }
  })();
  try {
    return await Promise.race([operation, new Promise((_, reject) => {
      timer = setTimeout(() => { controller.abort(); reject(new Error('upstream_unavailable')); }, timeoutMs);
    })]);
  } finally { clearTimeout(timer); }
}
