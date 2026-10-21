import { randomUUID } from 'node:crypto';
import { access, mkdir, readFile } from 'node:fs/promises';
import { constants } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { resolve } from 'node:path';

const root = fileURLToPath(new URL('../', import.meta.url));
const localCompiler = resolve(root, '.tools/bicep');
const environment = {
  ...process.env,
  ...(process.platform === 'darwin' && process.arch === 'arm64' ? { DOTNET_ReadyToRun: '0' } : {}),
  BICEP_CLI_TELEMETRY_OPTOUT: '1',
  DOTNET_CLI_TELEMETRY_OPTOUT: '1',
  CLIS_SQL_ADMIN_GROUP_NAME: 'SYNTAX-FIXTURE-NOT-AN-ENTRA-GROUP',
  CLIS_SQL_ADMIN_GROUP_OBJECT_ID: randomUUID(),
  CLIS_API_IMAGE: 'example.invalid/syntax-fixture/api:compile-only',
  CLIS_WORKER_IMAGE: 'example.invalid/syntax-fixture/worker:compile-only',
};
let compiler = 'bicep';
try {
  await access(localCompiler, constants.X_OK);
  compiler = localCompiler;
} catch (error) {
  if (!['ENOENT', 'EACCES'].includes(error.code)) throw error;
}
const version = spawnSync(compiler, ['--version'], {
  encoding: 'utf8',
  env: environment,
  cwd: root,
});
if (version.error || version.status !== 0) {
  throw new Error(
    'Standalone Bicep is required. Run node scripts/install-bicep.mjs; Azure CLI is neither installed nor invoked.',
  );
}
if (!/Bicep CLI version 0\.48\.1\b/.test(version.stdout))
  throw new Error(`Expected Bicep 0.48.1, got: ${version.stdout.trim()}`);
console.log(version.stdout.trim());
console.log(
  'Parameter compilation uses transient child-process SYNTAX FIXTURES, never deployment values.',
);

const modules = [
  'identities',
  'monitoring',
  'container-registry',
  'container-apps-environment',
  'container-apps',
  'sql',
  'storage',
  'service-bus',
  'key-vault',
  'network',
  'health-data-services',
];
const sources = [
  'main.bicep',
  ...modules.map((name) => `modules/${name}.bicep`),
  ...['dev', 'test', 'staging', 'prod'].map((name) => `environments/${name}.bicepparam`),
];
const formatCheck = process.argv.includes('--format-check');
const requested = process.argv.slice(2).filter((argument) => argument !== '--format-check');
if (requested.some((source) => !sources.includes(source)))
  throw new Error('Only known, repository-local Bicep sources may be built.');
for (const source of requested.length ? requested : sources) {
  if (formatCheck) {
    const file = resolve(root, 'infrastructure/bicep', source);
    const result = spawnSync(compiler, ['format', file, '--stdout', '--insert-final-newline'], {
      encoding: 'utf8',
      env: environment,
      cwd: root,
    });
    if (result.error || result.status !== 0 || result.stderr.trim())
      throw new Error(`Native format validation failed: ${source}`);
    if (result.stdout !== (await readFile(file, 'utf8')))
      throw new Error(`Native Bicep formatting differs: ${source}`);
    console.log(`Format verified ${source}`);
    continue;
  }
  const parameters = source.endsWith('.bicepparam');
  const output = resolve(root, '.artifacts/bicep', source.replace(/\.bicep(param)?$/, '.json'));
  await mkdir(resolve(output, '..'), { recursive: true });
  const args = [
    parameters ? 'build-params' : 'build',
    resolve(root, 'infrastructure/bicep', source),
    '--no-restore',
    '--outfile',
    output,
  ];
  const result = spawnSync(compiler, args, { encoding: 'utf8', env: environment, cwd: root });
  if (result.stdout) process.stdout.write(result.stdout);
  if (result.stderr) process.stderr.write(result.stderr);
  if (result.error || result.status !== 0)
    throw new Error(`Local compilation failed: ${source}`, { cause: result.error });
  if (result.stderr.trim()) throw new Error(`Compiler diagnostics must be resolved: ${source}`);
  console.log(`Built ${source}`);
}
