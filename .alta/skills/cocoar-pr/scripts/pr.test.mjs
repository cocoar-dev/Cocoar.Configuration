// node --test .alta/skills/cocoar-pr/scripts/pr.test.mjs
import assert from 'node:assert/strict';
import test from 'node:test';
import { changedPipelineFiles, ciProblems, fileGateProblems, MUST_PASS } from './pr.mjs';

const mod = (filename) => ({ filename, status: 'modified' });
const add = (filename) => ({ filename, status: 'added' });
const del = (filename) => ({ filename, status: 'removed' });

// ── release pipeline ────────────────────────────────────────────────────────

test('a modified, removed or renamed file of the release pipeline is refused', () => {
  const files = [
    mod('.github/workflows/ci.yml'),
    del('scripts/release/npm-publish.mjs'),
    mod('src/dotnet-releaser.toml'),
    { filename: 'scripts/old.mjs', status: 'renamed', previous_filename: 'scripts/release/version.mjs' },
  ];
  assert.deepEqual(changedPipelineFiles(files), [
    '.github/workflows/ci.yml',
    'scripts/release/npm-publish.mjs',
    'src/dotnet-releaser.toml',
    'scripts/release/version.mjs → scripts/old.mjs',
  ]);
  assert.equal(fileGateProblems(files, files.length).length, 1);
  assert.deepEqual(fileGateProblems(files, files.length, { acceptRelease: true }), []);
});

test('code, docs and new files pass', () => {
  const files = [
    mod('src/Cocoar.Configuration/Core/ConfigManager.cs'),
    mod('website/guide/secrets/client-encryption.md'),
    add('scripts/new-tool.mjs'),
    mod('src/Cocoar.Configuration/Cocoar.Configuration.csproj'),
  ];
  assert.deepEqual(changedPipelineFiles(files), []);
  assert.deepEqual(fileGateProblems(files, files.length), []);
});

test('a rename into the pipeline counts', () => {
  const files = [{ filename: '.github/workflows/x.yml', status: 'renamed', previous_filename: 'docs/x.yml' }];
  assert.deepEqual(changedPipelineFiles(files), ['docs/x.yml → .github/workflows/x.yml']);
});

test('the scripts of the skills are guarded, also this one', () => {
  assert.deepEqual(changedPipelineFiles([mod('.alta/skills/cocoar-pr/scripts/pr.mjs')]), ['.alta/skills/cocoar-pr/scripts/pr.mjs']);
});

test('an incomplete file list is refused', () => {
  const problems = fileGateProblems([mod('README.md')], 3001);
  assert.equal(problems.length, 1);
  assert.match(problems[0], /incomplete/);
});

// ── CI of the head commit ───────────────────────────────────────────────────

const sha = 'abcdef1234567890';
const run = (databaseId, extra = {}) => ({ databaseId, event: 'pull_request', status: 'completed', headSha: sha, ...extra });
const passing = MUST_PASS.map((name) => ({ name, conclusion: 'success' }));

test('every required job succeeded in the ci.yml run of the head: ok', () => {
  assert.deepEqual(ciProblems({ sha, runs: [run(1)], jobs: passing, checks: [{ name: 'Pack', bucket: 'pass' }] }), []);
});

test('a skipped required job is refused', () => {
  const jobs = passing.map((j) => (j.name === 'Tests (macos-latest)' ? { ...j, conclusion: 'skipped' } : j));
  assert.match(ciProblems({ sha, runs: [run(1)], jobs, checks: [] }).join('\n'), /Tests \(macos-latest\).*skipped/);
});

test('a missing required job is refused', () => {
  const jobs = passing.filter((j) => j.name !== 'Pack');
  assert.match(ciProblems({ sha, runs: [run(1)], jobs, checks: [] }).join('\n'), /"Pack" is missing/);
});

test('no pull_request run for the head commit is refused', () => {
  assert.match(ciProblems({ sha, runs: [run(1, { event: 'push' })], jobs: passing, checks: [] }).join('\n'), /no pull_request run/);
});

test('any red check refuses', () => {
  assert.match(ciProblems({ sha, runs: [run(2)], jobs: passing, checks: [{ name: 'other', bucket: 'fail' }] }).join('\n'), /other not green/);
});
