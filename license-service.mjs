import { createHash, createPrivateKey, generateKeyPairSync, randomBytes, sign } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { createServer as httpServer } from 'node:http';
import { createServer as httpsServer } from 'node:https';
import { join, resolve } from 'node:path';
import { DatabaseSync } from 'node:sqlite';

const alphabet = '0123456789ABCDEFGHJKMNPQRSTVWXYZ';
const keyPattern = /^INT(?:-[0-9A-HJKMNP-TV-Z]{4}){3}$/;
const hexPattern = /^[0-9a-f]{64}$/;
const hash = (value) => createHash('sha256').update(value, 'utf8').digest('hex');
const protocol = 'itsNico-license-v1';
const [command, ...args] = process.argv.slice(2);
const options = Object.fromEntries(args.map(arg => {
    const match = /^--([a-z-]+)=(.+)$/.exec(arg);
    if (!match) throw new Error('Optionen werden als --name=wert übergeben.');
    return [match[1], match[2]];
}));
const directory = resolve(options.data ?? 'server-data');
const database = join(directory, 'licenses.sqlite');
const signingKey = join(directory, 'signing-key.pem');

function openDatabase() {
    const db = new DatabaseSync(database);
    db.exec('PRAGMA busy_timeout = 5000;');
    return db;
}

function issueKey() {
    const chars = Array.from(randomBytes(12), byte => alphabet[byte & 31]).join('');
    return 'INT-' + chars.match(/.{4}/g).join('-');
}

function initialize() {
    const count = Number(options.count ?? '10000');
    if (!Number.isInteger(count) || count < 1 || count > 10000) throw new Error('Anzahl muss zwischen 1 und 10000 liegen.');
    const exportFile = resolve(options.export ?? 'itsNico-Lizenzschluessel.txt');
    if (existsSync(database) || existsSync(signingKey) || existsSync(exportFile))
        throw new Error('Lizenzdaten oder Schlüsselliste existieren bereits. Wähle einen neuen Ordner und Exportpfad.');
    mkdirSync(directory, { recursive: true, mode: 0o700 });
    const pair = generateKeyPairSync('rsa', { modulusLength: 3072 });
    writeFileSync(signingKey, pair.privateKey.export({ type: 'pkcs8', format: 'pem' }), { flag: 'wx', mode: 0o600 });
    const pub = pair.publicKey.export({ format: 'jwk' });
    const b64 = (value) => Buffer.from(value, 'base64url').toString('base64');
    writeFileSync(join(directory, 'LicensePublicKey.xml'),
        '<RSAKeyValue><Modulus>' + b64(pub.n) + '</Modulus><Exponent>' + b64(pub.e) + '</Exponent></RSAKeyValue>',
        { flag: 'wx' });
    const db = openDatabase();
    db.exec('CREATE TABLE licenses (digest TEXT PRIMARY KEY NOT NULL, device TEXT, bound_at TEXT) STRICT;');
    const insert = db.prepare('INSERT OR IGNORE INTO licenses (digest) VALUES (?)');
    const keys = [];
    db.exec('BEGIN IMMEDIATE');
    try {
        while (keys.length < count) {
            const key = issueKey();
            if (insert.run(hash(key)).changes === 1) keys.push(key);
        }
        db.exec('COMMIT');
    } finally { db.close(); }
    writeFileSync(exportFile, keys.join('\n') + '\n', { flag: 'wx', mode: 0o600 });
    console.log(count + ' gültige, ungebundene Lizenzen erstellt.');
}

function serve() {
    if (!existsSync(database) || !existsSync(signingKey)) throw new Error('Lizenzdatenbank oder Signaturschlüssel fehlen.');
    const host = options.bind ?? '127.0.0.1';
    const port = Number(options.port ?? '8765');
    const loopback = host === '127.0.0.1' || host === '::1';
    if (Boolean(options.cert) !== Boolean(options['tls-key']) || (!loopback && !options.cert))
        throw new Error('Ohne TLS bindet der Dienst nur an die lokale Loopback-Adresse.');
    if (!Number.isInteger(port) || port < 1 || port > 65535) throw new Error('Ungültiger Port.');

    const privateKey = createPrivateKey(readFileSync(signingKey));
    const db = openDatabase();
    const redeem = db.prepare(`
        UPDATE licenses
        SET device = COALESCE(device, ?), bound_at = COALESCE(bound_at, strftime('%Y-%m-%dT%H:%M:%fZ','now'))
        WHERE digest = ? AND (device IS NULL OR device = ?)
        RETURNING digest`);
    const exists = db.prepare('SELECT 1 FROM licenses WHERE digest = ?');
    const invalidAttempts = new Map();
    const cleanup = setInterval(() => {
        const now = Date.now();
        for (const [ip, bucket] of invalidAttempts) if (bucket.until <= now) invalidAttempts.delete(ip);
    }, 60_000);
    cleanup.unref();
    function reply(res, status, message) {
        res.writeHead(status, { 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'no-store' });
        res.end(message);
    }

    const handle = (req, res) => {
        if (req.method === 'GET' && req.url === '/health') { reply(res, 200, 'ok'); return; }
        if (req.method !== 'POST' || req.url !== '/activate') { reply(res, 404, 'not_found'); return; }
        const ip = req.socket.remoteAddress;
        const now = Date.now();
        let bucket = invalidAttempts.get(ip);
        if (bucket && now >= bucket.until) { invalidAttempts.delete(ip); bucket = undefined; }
        if (bucket && bucket.count >= 40) { reply(res, 429, 'rate_limited'); req.resume(); return; }
        const failed = () => {
            const current = invalidAttempts.get(ip);
            if (current && current.until > Date.now()) current.count += 1;
            else if (invalidAttempts.size < 10000) invalidAttempts.set(ip, { count: 1, until: Date.now() + 60_000 });
        };
        let length = 0;
        const chunks = [];
        req.on('error', () => { if (!res.headersSent) res.destroy(); });
        req.on('data', chunk => {
            length += chunk.length;
            if (length > 512) { failed(); req.destroy(); return; }
            chunks.push(chunk);
        });
        req.on('end', () => {
            if (length > 512) return;
            const parts = Buffer.concat(chunks).toString('utf8').split('\n');
            const [key, device, nonce] = parts;
            if (parts.length !== 3 || !keyPattern.test(key) || !hexPattern.test(device) || !hexPattern.test(nonce)) {
                failed(); reply(res, 400, 'invalid_request'); return;
            }
            try {
                const digest = hash(key);
                if (!redeem.get(device, digest, device)) {
                    if (exists.get(digest)) reply(res, 409, 'bound_to_other_pc');
                    else { failed(); reply(res, 404, 'invalid_key'); }
                    return;
                }
                const proof = sign('RSA-SHA256', Buffer.from([protocol, key, device, nonce].join('\n')), privateKey);
                reply(res, 200, proof.toString('base64'));
            } catch {
                reply(res, 503, 'unavailable');
            }
        });
    };
    const server = options.cert
        ? httpsServer({ cert: readFileSync(resolve(options.cert)), key: readFileSync(resolve(options['tls-key'])), minVersion: 'TLSv1.2' }, handle)
        : httpServer(handle);
    server.requestTimeout = 12_000;
    server.headersTimeout = 8_000;
    server.listen(port, host, () => console.log('itsNico-Lizenzdienst lauscht auf Port ' + port + '.'));
}

if (command === 'init') initialize();
else if (command === 'serve') serve();
else if (command === 'status') {
    if (!existsSync(database)) throw new Error('Lizenzdatenbank fehlt.');
    const db = openDatabase();
    try { console.log(JSON.stringify(db.prepare('SELECT count(*) AS total, count(device) AS bound FROM licenses').get())); }
    finally { db.close(); }
} else throw new Error('Verwende init, serve oder status.');
