import { existsSync } from 'node:fs';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const localRoot = fileURLToPath(new URL('../.tools/dotnet/', import.meta.url));
const localExecutable = `${localRoot}${process.platform === 'win32' ? 'dotnet.exe' : 'dotnet'}`;
const useLocal = existsSync(localExecutable);
const child = spawn(useLocal ? localExecutable : 'dotnet', process.argv.slice(2), {
  stdio: 'inherit',
  env: {
    ...process.env,
    DOTNET_CLI_TELEMETRY_OPTOUT: '1',
    DOTNET_NOLOGO: '1',
    ...(useLocal ? { DOTNET_ROOT: localRoot } : {}),
  },
});

child.on('error', () => {
  console.error(
    'Install the .NET 10 SDK or place it in .tools/dotnet before running this command.',
  );
  process.exitCode = 1;
});
child.on('exit', (code, signal) => {
  process.exitCode = code ?? (signal ? 1 : 0);
});

for (const signal of ['SIGINT', 'SIGTERM']) {
  process.on(signal, () => child.kill(signal));
}
