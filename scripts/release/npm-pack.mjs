// Stamps the version into every npm package of src/ts, packs it, and writes manifest.json next to the tarballs.
//
//   node scripts/release/npm-pack.mjs <version> [--out artifacts/npm] [--sha <commit>]
//
// Runs after `pnpm build` (src/ts): dist/ never holds the version. `version` and `gitHead` (the commit) go into
// package.json; npm keeps gitHead, and npm-publish.mjs uses it to recognise a version that is already out.
// The stamped package.json is restored afterwards, so a local run leaves the checkout clean.

import fs from 'node:fs';
import path from 'node:path';
import { ROOT, fail, headSha, npmPackages, parseArgs, parseVersion, run, writeJson } from './lib.mjs';

const args = parseArgs(process.argv.slice(2));
const version = args._[0];
if (!parseVersion(version)) fail('usage: npm-pack.mjs <X.Y.Z[-label.N]> [--out artifacts/npm] [--sha <commit>]');
const sha = args.sha || headSha();
const out = path.resolve(ROOT, args.out || 'artifacts/npm');
fs.mkdirSync(out, { recursive: true });

const manifest = [];
for (const pkg of npmPackages()) {
  const original = fs.readFileSync(pkg.file, 'utf8');
  const { name } = pkg.json;
  const file = `${name.replace(/^@/, '').replace('/', '-')}-${version}.tgz`;
  try {
    writeJson(pkg.file, { ...pkg.json, version, gitHead: sha });
    run('pnpm', ['pack', '--pack-destination', out], { cwd: pkg.dir });
  } finally {
    fs.writeFileSync(pkg.file, original);
  }
  if (!fs.existsSync(path.join(out, file))) fail(`pnpm pack did not write ${file} for ${name}`);
  manifest.push({ name, version, gitHead: sha, file });
  console.log(`packed ${name}@${version} → ${file}`);
}
fs.writeFileSync(path.join(out, 'manifest.json'), `${JSON.stringify(manifest, null, 2)}\n`);
console.log(`${manifest.length} package(s) in ${path.relative(ROOT, out) || out}`);
