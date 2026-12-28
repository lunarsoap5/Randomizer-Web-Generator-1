import { execFileSync, execFile, ExecFileException } from 'child_process';
import { generatorExePath, resolveOutputPath } from 'src/config';
import { generatorEnvironment } from './secret';
import { isSeedId } from './security';

function callGenerator(...args: string[]) {
  const allowed = (args.length === 1 && ['print_ui_data', 'check_race_security'].includes(args[0])) ||
    (args.length === 2 && args[0] === 'print_seed_gen_results' && isSeedId(args[1]));
  if (!allowed) throw new Error('Generator command not permitted.');
  return execFileSync(generatorExePath, args, { env: { ...generatorEnvironment(args[0] === 'check_race_security'), TPRGEN_EXPECTED_OUTPUT_ROOT: resolveOutputPath() }, encoding: 'utf8', timeout: 30000, maxBuffer: 8 * 1024 * 1024, shell: false, killSignal: 'SIGKILL' });
}

interface callGeneratorCb {
  (error: ExecFileException | string | null, data?: string): void;
}

interface execFileCb {
  (error: ExecFileException | null, stdout: string, stderr: string): void;
}

function callGeneratorAsync(args: string[], cb: callGeneratorCb) {
  if (args.length !== 5 || args[0] !== 'generate2' || !args[1].startsWith('id') ||
      !isSeedId(args[1].slice(2)) || !['true', 'false'].includes(args[3]))
    throw new Error('Generator command not permitted.');
  const childProcess = execFile(
    generatorExePath,
    args,
    {
      env: { ...generatorEnvironment(args[3] === 'true'), TPRGEN_EXPECTED_OUTPUT_ROOT: resolveOutputPath() },
      maxBuffer: 4 * 1024 * 1024, timeout: 600000, shell: false, killSignal: 'SIGKILL'
    },
    <execFileCb>((error, stdout, stderr) => {
      if (error) {
        cb('Generator failed.');
      } else {
        cb(null, stdout);
      }
    })
  );

  return childProcess;
}

function callGeneratorMatchOutput(args: string[], cb: callGeneratorCb) {
  try { callGeneratorAsync(args, (error, output) => {
    if (error) {
      cb('Generator failed.');
    } else {
      if (!output) {
        cb('No output.');
        return;
      }

      const match = output.match(/SUCCESS:(\S+)/);
      if (match) {
        cb(null, match[1]);
      } else {
        cb('Generator did not report success.');
      }
    }
  }); } catch (_) { process.nextTick(() => cb('Generator failed.')); }
}

// function getGeneratorExePath() {
//   return generatorExePath;
// }

export { callGenerator, callGeneratorMatchOutput };
