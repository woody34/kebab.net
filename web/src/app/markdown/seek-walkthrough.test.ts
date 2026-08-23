import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { seekWalkthrough } from "./seek-walkthrough.ts";

describe("walkthrough chapter seek", () => {
  it("jumps the video to the chapter start when metadata is ready", () => {
    let played = false;
    const video = {
      readyState: 1,
      currentTime: 0,
      play() {
        played = true;
        return Promise.resolve();
      },
      addEventListener() {
        throw new Error("should not wait for metadata");
      },
    };
    seekWalkthrough(video as unknown as HTMLVideoElement, 12.5);
    assert.equal(video.currentTime, 12.5);
    assert.equal(played, true);
  });

  it("waits for metadata before seeking a video that has not loaded yet", () => {
    const listeners: Record<string, () => void> = {};
    const video = {
      readyState: 0,
      currentTime: 0,
      play() {
        return Promise.resolve();
      },
      addEventListener(name: string, handler: () => void) {
        listeners[name] = handler;
      },
    };
    seekWalkthrough(video as unknown as HTMLVideoElement, 8);
    assert.equal(video.currentTime, 0);
    listeners["loadedmetadata"]?.();
    assert.equal(video.currentTime, 8);
  });
});
