/** Jump an HTML video to a walkthrough chapter once it can seek. */
export function seekWalkthrough(video: HTMLVideoElement, startSec: number): void {
  if (!Number.isFinite(startSec) || startSec < 0) {
    return;
  }
  const jump = (): void => {
    video.currentTime = startSec;
    void video.play();
  };
  if (video.readyState >= HTMLMediaElement.HAVE_METADATA) {
    jump();
    return;
  }
  video.addEventListener("loadedmetadata", jump, { once: true });
}

export function seekWalkthroughFromChapter(
  event: Event,
  startSec: number,
): void {
  const host = event.currentTarget;
  if (!(host instanceof Element)) {
    return;
  }
  const video = host.closest(".walkthrough")?.querySelector("video");
  if (video instanceof HTMLVideoElement) {
    seekWalkthrough(video, startSec);
  }
}
