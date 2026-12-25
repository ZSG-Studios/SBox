// Import first: temporary files go to .data_drn/tmp/qa, not %TEMP% (Work Brief, "One data folder").
import { mkdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const tmp = fileURLToPath(new URL('../.data_drn/tmp/qa', import.meta.url));
mkdirSync(tmp, { recursive: true });
process.env.TEMP = process.env.TMP = process.env.TMPDIR = tmp;
