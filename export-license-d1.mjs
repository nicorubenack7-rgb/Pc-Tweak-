import { DatabaseSync } from 'node:sqlite';
import { existsSync, writeFileSync } from 'node:fs';

const [, , source, output] = process.argv;
if (!source || !output || !existsSync(source)) throw new Error('Verwendung: node export-license-d1.mjs server-data/licenses.sqlite d1-import.sql');
const db = new DatabaseSync(source, { readOnly: true });
const hex = /^[0-9a-f]{64}$/;
const statements = ['CREATE TABLE IF NOT EXISTS licenses (digest TEXT PRIMARY KEY NOT NULL, device TEXT, bound_at TEXT) STRICT;'];
let values = [];
try {
    for (const { digest, device, bound_at } of db.prepare('SELECT digest, device, bound_at FROM licenses').iterate()) {
        if (!hex.test(digest) || (device !== null && !hex.test(device))
            || (bound_at !== null && !/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z$/.test(bound_at)))
            throw new Error('Die Bestandsdatenbank enthält ein unerwartetes Feldformat.');
        const literal = value => value === null ? 'NULL' : "'" + value + "'";
        values.push('(' + [digest, device, bound_at].map(literal).join(',') + ')');
        if (values.length === 100) {
            statements.push('INSERT OR IGNORE INTO licenses VALUES ' + values.join(',') + ';');
            values = [];
        }
    }
    if (values.length > 0) statements.push('INSERT OR IGNORE INTO licenses VALUES ' + values.join(',') + ';');
} finally { db.close(); }
writeFileSync(output, statements.join('\n') + '\n', { flag: 'wx', mode: 0o600 });
