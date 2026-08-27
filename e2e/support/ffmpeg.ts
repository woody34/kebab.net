import { execFileSync } from "node:child_process";
import { existsSync } from "node:fs";
import { homedir } from "node:os";
import { delimiter, join } from "node:path";

export const FFMPEG_INSTALL_HINT =
  "Argo polish needs ffmpeg and ffprobe on PATH. Install ffmpeg (macOS: brew install ffmpeg; Debian/Ubuntu: sudo apt install ffmpeg; Windows: winget install Gyan.FFmpeg) and re-run. Moon tasks often omit package-manager bins from PATH; this adapter also looks in Homebrew, Chocolatey, Scoop, and WinGet link folders.";

export function ffmpegFileName(name: "ffmpeg" | "ffprobe"): string {
  return process.platform === "win32" ? `${name}.exe` : name;
}

function searchDirs(): string[] {
  const hinted = [
    process.env.HOMEBREW_PREFIX ? join(process.env.HOMEBREW_PREFIX, "bin") : "",
    "/opt/homebrew/bin",
    "/usr/local/bin",
    "/opt/local/bin",
    join(homedir(), ".homebrew", "bin"),
    "/usr/bin",
    "/bin",
    process.env.LOCALAPPDATA
      ? join(process.env.LOCALAPPDATA, "Microsoft", "WinGet", "Links")
      : "",
    process.env.LOCALAPPDATA
      ? join(process.env.LOCALAPPDATA, "Programs", "ffmpeg", "bin")
      : "",
    join(process.env.ProgramFiles ?? "C:\\Program Files", "ffmpeg", "bin"),
    join(process.env["ProgramFiles(x86)"] ?? "C:\\Program Files (x86)", "ffmpeg", "bin"),
    "C:\\ffmpeg\\bin",
    join(process.env.ChocolateyInstall ?? "C:\\ProgramData\\chocolatey", "bin"),
    join(homedir(), "scoop", "shims"),
  ].filter((dir) => dir.length > 0);
  const fromPath = (process.env.PATH ?? "").split(delimiter).filter(Boolean);
  return [...fromPath, ...hinted];
}

function canRun(bin: string): boolean {
  if (!existsSync(bin)) {
    return false;
  }
  try {
    execFileSync(bin, ["-version"], { stdio: "pipe" });
    return true;
  } catch {
    return false;
  }
}

/** Directory that contains both ffmpeg and ffprobe, or null. */
export function ffmpegDir(): string | null {
  for (const dir of searchDirs()) {
    if (
      canRun(join(dir, ffmpegFileName("ffmpeg"))) &&
      canRun(join(dir, ffmpegFileName("ffprobe")))
    ) {
      return dir;
    }
  }
  return null;
}

export function hasFfmpeg(): boolean {
  return ffmpegDir() !== null;
}

/**
 * Put ffmpeg and ffprobe at the front of PATH so Argo's spawnSync("ffprobe")
 * and spawnSync("ffmpeg") resolve. Moon's task PATH often lacks Homebrew.
 */
export function ensureFfmpegOnPath(): string {
  const dir = ffmpegDir();
  if (dir === null) {
    throw new Error(FFMPEG_INSTALL_HINT);
  }
  const parts = (process.env.PATH ?? "").split(delimiter).filter(Boolean);
  process.env.PATH = [dir, ...parts.filter((part) => part !== dir)].join(delimiter);
  return dir;
}
