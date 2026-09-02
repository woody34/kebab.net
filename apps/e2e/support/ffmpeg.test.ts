import { test } from "node:test";
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { delimiter } from "node:path";
import {
  FFMPEG_INSTALL_HINT,
  ensureFfmpegOnPath,
  ffmpegDir,
  ffmpegFileName,
  hasFfmpeg,
} from "./ffmpeg.ts";

test("ffmpegFileName uses .exe only on Windows", () => {
  if (process.platform === "win32") {
    assert.equal(ffmpegFileName("ffmpeg"), "ffmpeg.exe");
    assert.equal(ffmpegFileName("ffprobe"), "ffprobe.exe");
  } else {
    assert.equal(ffmpegFileName("ffmpeg"), "ffmpeg");
    assert.equal(ffmpegFileName("ffprobe"), "ffprobe");
  }
});

test("ensureFfmpegOnPath puts ffprobe on PATH when the binaries exist", (t) => {
  if (!hasFfmpeg()) {
    t.skip(FFMPEG_INSTALL_HINT);
    return;
  }
  const dir = ensureFfmpegOnPath();
  assert.equal(process.env.PATH?.split(delimiter)[0], dir);
  execFileSync("ffprobe", ["-version"], { stdio: "pipe" });
  execFileSync("ffmpeg", ["-version"], { stdio: "pipe" });
  assert.ok(ffmpegDir());
});
