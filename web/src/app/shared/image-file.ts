const TYPES: Record<string, string> = {
  png: "image/png",
  jpg: "image/jpeg",
  jpeg: "image/jpeg",
  webp: "image/webp",
  svg: "image/svg+xml",
};

export function isAllowedImage(file: File, extensions: string[]): boolean {
  const name = file.name.toLowerCase();
  if (extensions.some((ext) => name.endsWith(`.${ext}`))) {
    return true;
  }
  return extensions.some((ext) => file.type === TYPES[ext]);
}
