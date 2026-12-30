const keyPattern = /^INT(?:-[0-9A-HJKMNP-TV-Z]{4}){3}$/;
const hexPattern = /^[0-9a-f]{64}$/;
const encode = value => new TextEncoder().encode(value);
const respond = (body, status = 200) => new Response(body, {
    status, headers: { 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'no-store' },
});

async function signature(pem, message) {
    const body = pem.replace(/-----BEGIN PRIVATE KEY-----|-----END PRIVATE KEY-----|\s+/g, '');
    const key = await crypto.subtle.importKey('pkcs8', Uint8Array.from(atob(body), c => c.charCodeAt(0)),
        { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' }, false, ['sign']);
    const bytes = await crypto.subtle.sign('RSASSA-PKCS1-v1_5', key, encode(message));
    return btoa(String.fromCharCode(...new Uint8Array(bytes)));
}

async function readBody(request) {
    if (!request.body) return null;
    const reader = request.body.getReader();
    const bytes = new Uint8Array(512);
    let length = 0;
    try {
        while (true) {
            const chunk = await reader.read();
            if (chunk.done) return new TextDecoder().decode(bytes.subarray(0, length));
            if (length + chunk.value.length > bytes.length) {
                await reader.cancel();
                return null;
            }
            bytes.set(chunk.value, length);
            length += chunk.value.length;
        }
    } finally { reader.releaseLock(); }
}

async function activate(request, env) {
    const allowed = await env.ACTIVATION_LIMIT.limit({ key: request.headers.get('CF-Connecting-IP') || 'unknown' });
    if (!allowed.success) return respond('rate_limited', 429);
    const body = await readBody(request);
    const fields = body?.split('\n') ?? [];
    const [key, device, nonce] = fields;
    if (fields.length !== 3 || !keyPattern.test(key) || !hexPattern.test(device) || !hexPattern.test(nonce))
        return respond('invalid_request', 400);
    const digest = Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', encode(key))),
        byte => byte.toString(16).padStart(2, '0')).join('');
    const session = env.LICENSES.withSession('first-primary');
    const select = () => session.prepare('SELECT device FROM licenses WHERE digest = ?').bind(digest).first();
    let row = await select();
    if (!row) return respond('invalid_key', 404);
    if (row.device === null) {
        row = await session.prepare(`
            UPDATE licenses
            SET device = ?, bound_at = strftime('%Y-%m-%dT%H:%M:%fZ','now')
            WHERE digest = ? AND device IS NULL
            RETURNING device`).bind(device, digest).first() ?? await select();
    }
    if (!row || row.device !== device) return respond('bound_to_other_pc', 409);
    return respond(await signature(env.LICENSE_SIGNING_KEY, ['itsNico-license-v1', key, device, nonce].join('\n')));
}

export default {
    async fetch(request, env) {
        const url = new URL(request.url);
        try {
            if (!env.LICENSE_SIGNING_KEY) return respond('unavailable', 503);
            if (request.method === 'GET' && url.pathname === '/health') {
                const challenge = url.searchParams.get('challenge');
                if (!challenge || !hexPattern.test(challenge)) return respond('invalid_request', 400);
                const state = await env.LICENSES.prepare('SELECT 1 AS ready FROM licenses LIMIT 1').first();
                if (!state?.ready) return respond('unavailable', 503);
                return respond(await signature(env.LICENSE_SIGNING_KEY, 'itsNico-health-v1\n' + challenge));
            }
            if (request.method === 'POST' && url.pathname === '/activate') return await activate(request, env);
            return respond('not_found', 404);
        } catch { return respond('unavailable', 503); }
    },
};
