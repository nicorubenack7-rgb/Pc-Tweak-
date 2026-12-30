import { createPublicKey, randomBytes, verify } from 'node:crypto';
import { readFileSync } from 'node:fs';

const endpoint = new URL(process.argv[2]);
if (endpoint.protocol !== 'https:' || endpoint.pathname !== '/activate' || endpoint.search || endpoint.hash
    || endpoint.username || endpoint.password || ['localhost', '127.0.0.1', '[::1]'].includes(endpoint.hostname))
    throw new Error('Erwartet wird eine öffentliche HTTPS-Adresse mit Pfad /activate.');

const xml = readFileSync(new URL('./LicensePublicKey.xml', import.meta.url), 'utf8');
const component = tag => Buffer.from(xml.split('<' + tag + '>')[1].split('</' + tag + '>')[0], 'base64').toString('base64url');
const signer = createPublicKey({ format: 'jwk', key: { kty: 'RSA', n: component('Modulus'), e: component('Exponent') } });
const nonce = randomBytes(32).toString('hex');
const health = new URL('/health', endpoint);
health.searchParams.set('challenge', nonce);
let result;
for (let attempt = 0; attempt < 5; attempt++) {
    try { result = await fetch(health, { redirect: 'error', signal: AbortSignal.timeout(8000) }); }
    catch (error) { if (attempt === 4) throw error; }
    if (result && (result.ok || ![404, 502, 503, 504].includes(result.status))) break;
    if (attempt < 4) await new Promise(resolve => setTimeout(resolve, 2000));
}
if (!result) throw new Error('Der neue Lizenzdienst hat noch nicht geantwortet.');
if (!result.ok) throw new Error('Der Lizenzdienst ist erreichbar, aber meldet HTTP ' + result.status + '.');
const proof = await result.text();
if (proof.length > 1024 || !verify('RSA-SHA256', Buffer.from('itsNico-health-v1\n' + nonce),
    signer, Buffer.from(proof, 'base64'))) throw new Error('Die Adresse verwendet einen anderen Lizenzsignaturschlüssel.');
console.log('Lizenzdienst und Signatur bestätigt. Es wurde kein Lizenzschlüssel aktiviert.');
