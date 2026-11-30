#!/usr/bin/env node
// Merging a pull request of Cocoar.Configuration the way AGENTS.md wants it (skill cocoar-pr).
//
//   node .alta/skills/cocoar-pr/scripts/pr.mjs view N
//   node .alta/skills/cocoar-pr/scripts/pr.mjs merge N [--title "<type>(<scope>): <subject>" | --keep-title]
//        [--accept-release-change]
//
// merge: judges the title (scripts/commit-types.mjs) and corrects the pull request title when --title differs (the
// release notes read the pull request title), waits for the checks, then decides for the head commit the checks
// belong to: the required jobs (MUST_PASS) of the ci.yml run of that commit succeeded, nothing else is red, and the
// file gate below passes. It squash-merges exactly that commit (--match-head-commit) with "<title> (#N)" as the
// commit subject; when the head moved meanwhile, it waits and decides again. The branch is deleted unless it belongs
// to a fork. Only when the maintainer asked for the merge.
//
// File gate: it refuses a pull request that modifies, removes or renames a file of the release pipeline
// (RELEASE_PIPELINE: the workflows, the release scripts, the dotnet-releaser configuration, the scripts of the
// skills, the version settings). Those files decide what a tag publishes, with the credentials of the repository, so
// only the maintainer's explicit OK lets them through: --accept-release-change. It refuses when the file list is
// incomplete (the API lists at most 3000 files).
//
// The gate is this file as it is in the maintainer's checkout of develop, not the pull request's copy: run it from
// an up-to-date develop. A pull request that changes this script is refused by the gate above.

import { spawnSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { checkTitle } from '../../../../scripts/commit-types.mjs';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..', '..');

// Jobs of the ci.yml run of the head commit that must have succeeded, not only been skipped: a skipped build is no
// build. Checked in that run, not by display name among all checks, where any workflow could add a namesake. The
// title is not a CI check: this script judges it (checkTitle) and corrects it before the merge.
export const CI_WORKFLOW = 'ci.yml';
export const MUST_PASS = [
  'Tests (ubuntu-latest)',
  'Tests (windows-latest)',
  'Tests (macos-latest)',
  'TypeScript client (@cocoar/secrets)',
  'Agent Skill matches the docs',
  'Pack',
];

// Prefixes (ending in /) and exact paths of the files that decide what a release publishes.
export const RELEASE_PIPELINE = [
  '.github/workflows/',
  'scripts/',
  '.alta/skills/',
  'src/dotnet-releaser.toml',
  'src/Directory.Build.props',
  'src/Directory.Build.targets',
];

const isPipeline = (name) =>
  typeof name === 'string' && RELEASE_PIPELINE.some((p) => (p.endsWith('/') ? name.startsWith(p) : name === p));

const CHANGING = ['modified', 'changed', 'removed'];

/**
 * The existing files of the release pipeline a pull request modifies, removes or renames, from its files as the
 * GitHub API lists them ({ filename, status, previous_filename }). New files pass, unless a rename moves one in.
 */
export function changedPipelineFiles(files) {
  const changed = [];
  for (const f of files) {
    if (CHANGING.includes(f.status) && isPipeline(f.filename)) changed.push(f.filename);
    else if (f.status === 'renamed' && (isPipeline(f.previous_filename) || isPipeline(f.filename))) {
      changed.push(`${f.previous_filename} → ${f.filename}`);
    }
  }
  return changed;
}

/**
 * Why the files of a pull request forbid the merge; empty when they allow it. `changedFiles` is the pull request's
 * `changed_files`: the files API stops at 3000 entries, and a cut list must not pass for a complete one.
 */
export function fileGateProblems(files, changedFiles, { acceptRelease = false } = {}) {
  if (files.length !== changedFiles) {
    return [`the file list is incomplete: the API listed ${files.length} of ${changedFiles} changed files, so the gate cannot judge it`];
  }
  const pipeline = changedPipelineFiles(files);
  if (pipeline.length && !acceptRelease) {
    return [`changes the release pipeline:\n${list(pipeline)}\n  These files decide what a tag publishes. Merge only when the maintainer has reviewed them and says so: --accept-release-change`];
  }
  return [];
}

/**
 * Whether the required jobs passed for `sha`, judged only in the latest `pull_request` run of ci.yml for that commit
 * (`runs` from `gh run list --workflow ci.yml --commit <sha>`, `jobs` from `gh run view <id> --json jobs`, the
 * latest attempt), and that no check of the pull request is red (`checks` from `gh pr checks`). A check named like a
 * required job in another workflow counts for nothing.
 */
export function ciProblems({ sha, runs, jobs, checks, required = MUST_PASS }) {
  const problems = [];
  const red = checks.filter((c) => !['pass', 'skipping'].includes(c.bucket));
  if (red.length) problems.push(`${red.map((c) => c.name).join(', ')} not green`);
  const run = latestRun(runs, sha);
  if (!run) return [...problems, `no pull_request run of ${CI_WORKFLOW} for ${sha.slice(0, 8)}`];
  if (run.status !== 'completed') problems.push(`the ${CI_WORKFLOW} run ${run.databaseId} is ${run.status}`);
  for (const name of required) {
    const found = jobs.filter((j) => j.name === name);
    if (!found.length) problems.push(`job "${name}" is missing in the ${CI_WORKFLOW} run ${run.databaseId}`);
    else if (found.some((j) => j.conclusion !== 'success')) problems.push(`job "${name}" did not succeed in the ${CI_WORKFLOW} run ${run.databaseId}: ${found.map((j) => j.conclusion || j.status).join(', ')}`);
  }
  return problems;
}

/** The newest pull_request run of `sha` among `runs`. */
export function latestRun(runs, sha) {
  return runs
    .filter((r) => r.event === 'pull_request' && r.headSha === sha)
    .sort((a, b) => b.databaseId - a.databaseId)[0];
}

const list = (items) => items.map((f) => `  ${f}`).join('\n');

function gh(args, { check = true } = {}) {
  const r = spawnSync('gh', args, { cwd: ROOT, encoding: 'utf8', maxBuffer: 64 << 20 });
  if (check && r.status !== 0) die(`gh ${args.slice(0, 3).join(' ')}… failed: ${(r.stderr || '').trim()}`);
  return (r.stdout || '').trim();
}
const ghJson = (args) => JSON.parse(gh(args) || 'null');
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
function die(message) {
  console.error(`error: ${message}`);
  process.exit(1);
}

function view(number) {
  return ghJson(['pr', 'view', String(number), '--json', 'number,title,author,isCrossRepository,headRefName,headRefOid,baseRefOid,state,mergeable,url,files']);
}

/** The files of a pull request with their status (gh pr view has no status), and its changed_files count. */
function prFiles(number) {
  const out = gh(['api', `repos/{owner}/{repo}/pulls/${number}/files`, '--paginate', '--jq', '.[] | {filename, status, previous_filename}']);
  const files = out ? out.split('\n').map((line) => JSON.parse(line)) : [];
  const changedFiles = Number(gh(['api', `repos/{owner}/{repo}/pulls/${number}`, '--jq', '.changed_files']));
  return { files, changedFiles };
}

function prChecks(number) {
  const r = spawnSync('gh', ['pr', 'checks', String(number), '--json', 'name,bucket,workflow,link'], { cwd: ROOT, encoding: 'utf8' });
  return JSON.parse(r.stdout || '[]');
}

/** The ci.yml runs of a commit and the jobs of the newest pull_request run among them (its latest attempt). */
function ciRun(sha) {
  const runs = ghJson(['run', 'list', '--workflow', CI_WORKFLOW, '--commit', sha, '--json', 'databaseId,event,status,conclusion,headSha,attempt']) ?? [];
  const run = latestRun(runs, sha);
  const jobs = run ? ghJson(['run', 'view', String(run.databaseId), '--json', 'jobs']).jobs : [];
  return { runs, jobs };
}

/** Waits until no check of the pull request is pending. */
async function waitForChecks(number, { minutes = 40 } = {}) {
  const started = Date.now();
  const deadline = started + minutes * 60_000;
  for (;;) {
    const checks = prChecks(number);
    const pending = checks.filter((c) => c.bucket === 'pending');
    if (checks.length && !pending.length) return checks;
    // GitHub starts no checks for a pull request that conflicts with its base, or when Actions are off.
    if (!checks.length && Date.now() - started > 3 * 60_000) die(`no checks started for #${number} after 3 minutes: conflicts with the base, or no workflow run`);
    if (Date.now() > deadline) die(`checks of #${number} still pending after ${minutes} minutes`);
    await sleep(10_000);
  }
}

async function merge(number, { newTitle, keepTitle, acceptRelease }) {
  const pr = view(number);
  if (pr.state !== 'OPEN') die(`#${number} is ${pr.state}`);
  console.log(`#${number} ${pr.title}\n  by @${pr.author.login}${pr.isCrossRepository ? ' (fork)' : ''}, ${pr.files.length} file(s), ${pr.url}`);

  // Conflicts first: GitHub computes them lazily (UNKNOWN), and starts no checks while they exist.
  let state = pr.mergeable;
  for (let i = 0; state === 'UNKNOWN' && i < 12; i += 1) {
    await sleep(5_000);
    state = view(number).mergeable;
  }
  if (state === 'CONFLICTING') {
    die(`#${number} conflicts with ${pr.isCrossRepository ? 'the base: ask the contributor to update the branch' : 'the base: update the branch (merge or rebase origin/develop) and push'}; no checks run until then`);
  }

  // Early answer, so nobody waits 40 minutes for a refusal; the verdict that counts is the one below.
  const early = prFiles(number);
  const earlyProblems = fileGateProblems(early.files, early.changedFiles, { acceptRelease });
  if (earlyProblems.length) die(`#${number} ${earlyProblems.join(`\nerror: #${number} `)}`);

  let title = pr.title;
  if (newTitle && newTitle !== pr.title) {
    const problem = checkTitle(newTitle);
    if (problem) die(problem);
    gh(['pr', 'edit', String(number), '--title', newTitle]);
    console.log(`  title corrected:\n    was: ${pr.title}\n    now: ${newTitle}`);
    title = newTitle;
  } else {
    const problem = checkTitle(title);
    if (problem && !keepTitle) {
      die(`${problem}\n  It would land under "Misc" in the release notes. Correct it with --title "<type>(<scope>): <subject>", or keep it on purpose with --keep-title.`);
    }
    if (problem) console.log(`  title kept as it is (--keep-title): it lands under "Misc" in the release notes`);
  }

  // Decide for one head commit and merge exactly that one. When a push moves the head while we look, start over.
  for (;;) {
    console.log('  waiting for the checks…');
    await waitForChecks(number);
    const head = view(number);
    if (head.state !== 'OPEN') die(`#${number} is ${head.state}`);
    const sha = head.headRefOid;
    const { files, changedFiles } = prFiles(number);
    const checks = prChecks(number);
    const { runs, jobs } = ciRun(sha);
    if (view(number).headRefOid !== sha) {
      console.log(`  the head moved past ${sha.slice(0, 8)} while deciding: waiting again`);
      continue;
    }

    console.log(`  head ${sha.slice(0, 8)}:`);
    for (const c of checks) console.log(`    ${c.bucket === 'pass' ? 'ok  ' : c.bucket === 'skipping' ? '-   ' : 'FAIL'} ${c.workflow ? `${c.workflow} / ` : ''}${c.name}: ${c.bucket}`);
    const problems = [...fileGateProblems(files, changedFiles, { acceptRelease }), ...ciProblems({ sha, runs, jobs, checks })];
    if (problems.length) die(`#${number} not merged:\n${problems.map((p) => `  - ${p}`).join('\n')}`);
    if (acceptRelease) {
      const accepted = changedPipelineFiles(files);
      if (accepted.length) console.log(`  accepted by the maintainer (--accept-release-change):\n${list(accepted)}`);
    }

    const subject = `${title} (#${number})`;
    const r = spawnSync('gh', ['pr', 'merge', String(number), '--squash', '--match-head-commit', sha, '--subject', subject, ...(pr.isCrossRepository ? [] : ['--delete-branch'])], { cwd: ROOT, encoding: 'utf8' });
    if (r.status !== 0) {
      if (view(number).headRefOid !== sha) {
        console.log(`  the head moved past ${sha.slice(0, 8)} before the merge: waiting again`);
        continue;
      }
      die(`gh pr merge failed: ${(r.stderr || '').trim()}`);
    }
    const merged = ghJson(['pr', 'view', String(number), '--json', 'mergeCommit,baseRefName']);
    console.log(`  squash-merged ${sha.slice(0, 8)} into ${merged.baseRefName}: ${merged.mergeCommit.oid.slice(0, 8)} ${subject}`);
    if (pr.author.login !== gh(['api', 'user', '-q', '.login'])) console.log(`  thank @${pr.author.login} in the next release`);
    return;
  }
}

function parse(argv) {
  const args = { _: [] };
  for (let i = 0; i < argv.length; i += 1) {
    if (argv[i] === '--title') args.title = argv[++i];
    else if (argv[i] === '--keep-title') args.keepTitle = true;
    else if (argv[i] === '--accept-release-change') args.acceptRelease = true;
    else args._.push(argv[i]);
  }
  return args;
}

// Run only as a script: pr.test.mjs imports the decision functions.
async function main() {
  const [command, ...rest] = process.argv.slice(2);
  const args = parse(rest);
  if (command === 'view' && args._[0]) {
    const pr = view(args._[0]);
    console.log(JSON.stringify({ ...pr, files: pr.files.map((f) => f.path), titleProblem: checkTitle(pr.title) }, null, 2));
  } else if (command === 'merge' && args._[0]) {
    await merge(Number(args._[0]), {
      newTitle: args.title,
      keepTitle: args.keepTitle === true,
      acceptRelease: args.acceptRelease === true,
    });
  } else {
    console.log('usage: pr.mjs view N | pr.mjs merge N [--title "<type>(<scope>): <subject>" | --keep-title] [--accept-release-change]');
    process.exit(command ? 1 : 0);
  }
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) await main();
