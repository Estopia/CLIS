import { createHash } from 'node:crypto';
import { chmod, mkdir, readFile, rename, rm, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';

const version = '0.48.1';
const assets = {
  'darwin-arm64': [
    'bicep-osx-arm64',
    '62cd5958c62fa1b738e9b69f24799fabddb90ed83fdb7d6d2563dde376ce479d',
  ],
  'linux-x64': [
    'bicep-linux-x64',
    'b09ec25a9d376c1f8e33ede6ed22b587f915ad68488d5db77a6f9541748c7f6e',
  ],
};
const selected = assets[`${process.platform}-${process.arch}`];
if (!selected)
  throw new Error('Pinned Bicep installation supports macOS arm64 and Linux x64 only.');
const [asset, expectedDigest] = selected;
const destination = fileURLToPath(new URL('../.tools/bicep', import.meta.url));
const digest = (buffer) => createHash('sha256').update(buffer).digest('hex');

async function install() {
  try {
    if (digest(await readFile(destination)) === expectedDigest) {
      await chmod(destination, 0o755);
      console.log(`Bicep ${version}: existing ${asset} SHA256 verified.`);
      return;
    }
  } catch (error) {
    if (error.code !== 'ENOENT') throw error;
  }
  const response = await fetch(
    `https://github.com/Azure/bicep/releases/download/v${version}/${asset}`,
    {
      signal: AbortSignal.timeout(120_000),
    },
  );
  if (!response.ok) throw new Error(`Official Bicep download failed: HTTP ${response.status}`);
  const buffer = Buffer.from(await response.arrayBuffer());
  if (digest(buffer) !== expectedDigest)
    throw new Error('Bicep SHA256 mismatch; refusing installation.');
  await mkdir(fileURLToPath(new URL('../.tools/', import.meta.url)), { recursive: true });
  const temporary = `${destination}.${process.pid}.tmp`;
  try {
    await writeFile(temporary, buffer, { mode: 0o755, flag: 'wx' });
    await rename(temporary, destination);
    await chmod(destination, 0o755);
  } finally {
    await rm(temporary, { force: true });
  }
  console.log(`Bicep ${version}: installed ${asset}, SHA256 ${expectedDigest}.`);
}

await install();
