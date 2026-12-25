import wordmark from "../../../assets/odduninstaller-name.svg?raw";

/** Drawn by scripts/logo/make.py, in a square of 512. */
export const LOGO = "M234.5 36.0A14.0 14.0 0 0 0 221.5 44.8L204.5 87.0A26.0 26.0 0 0 1 165.0 98.3L75.4 32.9A14.0 14.0 0 0 0 57.5 34.1L33.4 57.1A14.0 14.0 0 0 0 32.1 76.0L80.8 136.0A25.9 25.9 0 0 1 64.1 178.0L30.2 182.4A14.0 14.0 0 0 0 18.0 196.3L18.0 228.4A14.0 14.0 0 0 0 29.4 242.2L76.6 251.1A22.0 22.0 0 0 1 94.2 269.6L120.5 452.0A28.0 28.0 0 0 0 148.3 476.0L363.7 476.0A28.0 28.0 0 0 0 391.5 452.0L417.8 269.6A22.0 22.0 0 0 1 435.4 251.1L482.6 242.2A14.0 14.0 0 0 0 494.0 228.4L494.0 196.3A14.0 14.0 0 0 0 481.8 182.4L447.9 178.0A25.9 25.9 0 0 1 431.2 136.0L479.9 76.0A14.0 14.0 0 0 0 478.6 57.1L454.5 34.1A14.0 14.0 0 0 0 436.6 32.9L347.0 98.3A26.0 26.0 0 0 1 307.5 87.0L290.5 44.8A14.0 14.0 0 0 0 277.5 36.0ZM180.0 252.0A16.0 16.0 0 0 1 196.0 236.0L316.0 236.0A16.0 16.0 0 0 1 332.0 252.0L332.0 376.0A16.0 16.0 0 0 1 316.0 392.0L196.0 392.0A16.0 16.0 0 0 1 180.0 376.0Z";

// The family's script writes the name with its font: https://github.com/jasperdevs/odd-suite/blob/main/font/wordmark.py
const box = /viewBox="([^"]+)"/.exec(wordmark)![1];
const [mark, letters] = [...wordmark.matchAll(/ d="([^"]+)"/g)].map((path) => path[1]);
const place = /transform="([^"]+)"/.exec(wordmark)![1];

/** The name in the letters of the family. The logo is its O. */
export const Name = () => (
  <svg className="name" viewBox={box} fill="currentColor" role="img" aria-label="OddUninstaller">
    <path className="mark" fillRule="evenodd" d={mark} />
    <path transform={place} d={letters} />
  </svg>
);

/** The bin, in the color of the text around it. */
export default function Logo() {
  return (
    <svg className="logo" viewBox="10 18 492 476" fill="currentColor" aria-hidden="true">
      <path fillRule="evenodd" d={LOGO} />
    </svg>
  );
}
