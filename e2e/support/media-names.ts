export function rawVideoName(slug: string): string {
  return `${slug}.raw.webm`;
}

export function polishedVideoName(slug: string): string {
  return `${slug}.mp4`;
}

export function captionsName(slug: string): string {
  return `${slug}.vtt`;
}
