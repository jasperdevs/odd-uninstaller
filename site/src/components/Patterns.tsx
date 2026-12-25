import { useEffect, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { LOGO } from "./Logo";
import { t } from "../i18n";

/** Pictures made from the logo. Each one shows what its place on the page is about, and moves while it can be seen. */
function Moving({ name, children }: { name: string; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null);
  const [seen, setSeen] = useState(false);
  useEffect(() => {
    const watcher = new IntersectionObserver(([entry]) => setSeen(entry.isIntersecting));
    watcher.observe(ref.current!);
    return () => watcher.disconnect();
  }, []);
  return <div ref={ref} className={`moving ${name} ${seen ? "" : "unseen"}`} aria-hidden="true">{children}</div>;
}

const BLUE = "#0b2fb8", DEEP = "#08228a", MID = "#1b44d2", PALE = "#c3d0ff", WHITE = "#fff", RED = "#ff5a4f", BLACK = "#14171a";
const range = (n: number) => Array.from({ length: n }, (_, i) => i);
const wait = (seconds: number) => ({ animationDelay: `${seconds}s` }) as CSSProperties;

/** The logo around a point, this wide. What moves goes in the group, so it turns around that point. */
function Mark({ x, y, size, fill = WHITE, className, style, outline }: { x: number; y: number; size: number; fill?: string; className?: string; style?: CSSProperties; outline?: string }) {
  return (
    <g transform={`translate(${x} ${y})`}>
      <g className={className} style={style}>
        <g transform={`scale(${size / 480}) translate(-256 -256)`}>
          {outline && <path d={LOGO} fill={outline} stroke={outline} strokeWidth="90" strokeLinejoin="round" />}
          <path d={LOGO} fill={fill} fillRule="evenodd" />
        </g>
      </g>
    </g>
  );
}

const Panel = ({ children }: { children: ReactNode }) => (
  <svg viewBox="0 0 420 185" preserveAspectRatio="xMidYMid slice"><path fill={BLUE} d="M0 0h420v185H0z" />{children}</svg>
);

const Large = () => <i><svg viewBox="16 16 480 480"><path d={LOGO} fill="currentColor" fillRule="evenodd" /></svg></i>;

/** A large, faint logo that runs from one part of the home page into the next, behind everything. Now and then it snaps around. */
export const BigLogo = ({ at }: { at: "start" | "into-features" | "into-comparison" | "into-about" }) => <Moving name={`big-logo ${at}`}><Large /></Moving>;

/** The same on the other pages, cut off by an edge. */
export const Backdrop = ({ of }: { of: "low" | "left" | "peek" | "roll" }) => <Moving name={`backdrop ${of}`}><Large /></Moving>;

/** At the top: two large logos that go off now and then. */
export const HeroBursts = () => <div className="bursts" aria-hidden="true"><i /><i /></div>;

/** At the bottom: rings that go out from the download button. */
export const Rings = () => <Moving name="rings">{range(5).map((i) => <i key={i} style={wait(i * -1.8)} />)}</Moving>;

/**
 * Apps go by one at a time, and each is taken out of the row. Only transforms and opacity move, so that all of it
 * starts over in the same frame, which cannot be seen.
 */
export function GoneLine() {
  const middle = 17, app = <svg viewBox="0 0 100 100"><rect width="100" height="100" rx="24" fill={MID} /><path d="M50 24 76 50 50 76 24 50z" fill="#8ea6ff" /></svg>;
  return (
    <Moving name="snap-line">
      <div className="line">
        {range(middle * 2 + 2).map((i) => (
          <span key={i}>{app}{i <= middle + 1 && <span className={i <= middle ? "shot" : "shot next"} />}</span>
        ))}
      </div>
      <b><em /></b>
    </Moving>
  );
}

/** About the name: rows of the same frame, until one snaps into the logo and the others make room. */
export function OddOneOut() {
  const odd = { x: 4, y: 1 };
  return (
    <Moving name="odd-one">
      <svg viewBox="0 0 616 352">
        <path fill={BLUE} d="M0 0h616v352H0z" />
        {range(7).flatMap((i) => range(4).map((j) => {
          const dx = i - odd.x, dy = j - odd.y, far = Math.hypot(dx, dy), push = 21 / far ** 1.4;
          const style = { "--x": `${(dx / far) * push}px`, "--y": `${(dy / far) * push}px`, "--turn": `${(dx * 9) / far ** 1.4}deg` } as CSSProperties;
          return far > 0 && <g key={`${i} ${j}`} transform={`translate(${i * 84 + 56} ${j * 84 + 50})`}><rect className="pushed" style={style} x="-23" y="-19" width="46" height="38" rx="9" fill="none" stroke="#5b7cf2" strokeWidth="9" /></g>;
        }))}
        <g transform={`translate(${odd.x * 84 + 56} ${odd.y * 84 + 50})`}><rect className="was-plain" x="-23" y="-19" width="46" height="38" rx="9" fill="none" stroke="#5b7cf2" strokeWidth="9" /></g>
        <Mark x={odd.x * 84 + 56} y={odd.y * 84 + 50} size={104} className="is-odd" />
      </svg>
    </Moving>
  );
}

/** Downloads: logos fill up like a progress bar. */
const Filling = () => (
  <Panel>
    {range(9).flatMap((i) => range(4).map((j) => (
      <Mark key={`${i} ${j}`} x={i * 46 + 26} y={j * 44 + 26} size={36} fill="currentColor" className="fill" style={wait(i * 0.28 + ((j * 5 + i * 3) % 4) * 0.07)} />
    )))}
  </Panel>
);

const HEART = [".xxx.xxx.", "xxxxxxxxx", "xxxxxxxxx", ".xxxxxxx.", "..xxxxx..", "...xxx...", "....x...."];

/** Donate: a heart that beats from its middle. */
const Heart = () => (
  <Panel>
    {range(17).flatMap((i) => HEART.map((row, j) => {
      const inside = row[i - 4] === "x", x = i * 25 + 10, y = j * 25 + 18;
      return inside
        ? <Mark key={`${i} ${j}`} x={x} y={y} size={23} className="beat" style={wait(Math.hypot(i - 8, j - 2.5) * 0.06)} />
        : <Mark key={`${i} ${j}`} x={x} y={y} size={11} fill={MID} />;
    }))}
  </Panel>
);

/** Privacy: lines of logos where some get blacked out. */
const Covering = () => (
  <Panel>
    {range(4).flatMap((j) => range(9).map((i) => i < [9, 7, 8, 5][j] && <Mark key={`${i} ${j}`} x={i * 44 + 34} y={j * 42 + 30} size={32} fill={i ? "#8ea6ff" : WHITE} />))}
    {[[2, 0, 3], [1, 1, 5], [4, 2, 4], [1, 3, 3]].map(([i, j, long], n) => (
      <rect key={n} className="cover" style={wait(n * 0.55)} x={i * 44 + 14} y={j * 42 + 12} width={long * 44 - 2} height="36" rx="3" fill={BLACK} />
    ))}
  </Panel>
);

/** A page that is not there: a selection looks everywhere for the one that is missing. */
const Searching = () => (
  <Panel>
    {range(7).flatMap((i) => range(3).map((j) => !(i === 4 && j === 1) && <Mark key={`${i} ${j}`} x={i * 58 + 36} y={j * 56 + 37} size={42} fill={(i + j) % 2 ? MID : "#8ea6ff"} />))}
    <g className="search"><path d="M-27-25h54v50h-54z" fill="none" stroke={WHITE} strokeWidth="2.500" />{[[-27, -25], [27, -25], [-27, 25], [27, 25]].map(([x, y]) => <circle key={`${x} ${y}`} cx={x} cy={y} r="4.500" fill={WHITE} />)}</g>
  </Panel>
);

const headers = { downloads: Filling, donate: Heart, privacy: Covering, missing: Searching };
export type HeaderPattern = keyof typeof headers;
export function HeaderPicture({ of }: { of: HeaderPattern }) {
  const Picture = headers[of];
  return <Moving name="header-picture"><Picture /></Moving>;
}

const stroke = (color: string, width = 5) => ({ fill: "none", stroke: color, strokeWidth: width, strokeLinecap: "round", strokeLinejoin: "round" }) as const;
const SHIELD = "M50 10 84 22v26c0 21-14 34-34 43-20-9-34-22-34-43V22z";
const words = { fontWeight: 700, textAnchor: "middle", dominantBaseline: "central" } as const;

const bin = <path d="M22 40h56l-6 48H28z" fill={PALE} />;
/** What each question is about, in the same order: [background, picture]. */
const tiles: [string, ReactNode][] = [
  [BLUE, <>{["10", "11"].map((n, i) => <g key={n} className="hop" style={wait(i * 0.5)}><Mark x={52 + i * 96} y={50} size={88} /><text x={52 + i * 96} y={62} fontSize="15" fill={BLUE} {...words}>{n}</text></g>)}</>],
  [PALE, <><path d={SHIELD} fill={BLUE} /><path className="slash" pathLength={1} d="m34 50 12 13 21-26" {...stroke(WHITE, 8)} /></>],
  [DEEP, <><rect className="drop-in" x="36" y="26" width="28" height="28" rx="6" fill="#5b7cf2" />{bin}</>],
  [MID, <><path d="M20 56v26h60V56" {...stroke(PALE)} /><rect className="go-up" x="36" y="46" width="28" height="28" rx="6" fill={WHITE} /></>],
  [WHITE, <><rect x="17" y="17" width="66" height="66" rx="14" {...stroke("#8ea6ff", 6)} /><text className="pulse" x="50" y="53" fontSize="46" fill={BLUE} {...words}>?</text></>],
  [PALE, <><path d="M16 66a34 34 0 0 1 68 0" {...stroke(BLUE, 8)} /><path className="stay-in" d="M50 66 50 40" {...stroke(RED, 6)} /></>],
  [BLUE, <><Mark x={50} y={70} size={40} />{[14, 25, 36].map((r, i) => <path key={r} className="vanish" style={wait(-i * 0.15)} d={`M${50 - r} ${52 - r * 0.45}A${r * 1.25} ${r * 1.25} 0 0 1 ${50 + r} ${52 - r * 0.45}`} {...stroke(PALE)} />)}<path className="slash" pathLength={1} d="M22 14 78 86" {...stroke(RED, 6)} /></>],
  [BLACK, <><path d="m16 34 16 16-16 16" {...stroke("#8ea6ff", 7)} /><path className="blink" d="M42 68h18" {...stroke(WHITE, 7)} /><Mark x={72} y={42} size={34} className="appear" /></>],
  [MID, <><path d="M34 46V34a16 16 0 0 1 32 0v12" {...stroke(PALE, 8)} /><rect x="22" y="44" width="56" height="42" rx="9" fill={WHITE} /><circle className="pulse" cx="50" cy="65" r="8" fill={BLUE} /></>],
  [PALE, <><rect x="14" y="20" width="72" height="60" rx="8" fill={WHITE} /><path d="M14 36h72" {...stroke(BLUE, 4)} /><path className="pulse" d="m40 48 20 20m0-20L40 68" {...stroke(RED, 6)} /></>],
  [DEEP, <><g className="around"><path d="M50 12a38 38 0 0 1 38 38M50 88a38 38 0 0 1-38-38" {...stroke("#8ea6ff", 6)} /><path d="m78 42 10 10 9-11M22 58 12 48 3 59" {...stroke("#8ea6ff", 6)} /></g><Mark x={50} y={50} size={40} /></>],
];

/** What each fact is about, in the same order. */
const factPictures: [string, ReactNode][] = [
  [BLUE, <g className="heartbeat"><path d="M50 87C22 68 10 53 10 36a21 21 0 0 1 40-9 21 21 0 0 1 40 9c0 17-12 32-40 51z" fill={WHITE} /><Mark x={50} y={47} size={40} fill={BLUE} /></g>],
  [PALE, <><path d="M50 18H20a8 8 0 0 0-8 8v48a8 8 0 0 0 8 8h30z" fill={WHITE} /><path d="M50 18h30a8 8 0 0 1 8 8v48a8 8 0 0 1-8 8H50z" fill={BLACK} /><Mark x={50} y={50} size={42} fill="#5b7cf2" className="half-turn" /></>],
  [DEEP, <><rect x="10" y="17" width="80" height="54" rx="7" fill={WHITE} /><path d="M50 72v12m-17 0h34" {...stroke(WHITE, 6)} /><Mark x={50} y={44} size={42} fill={BLUE} className="stay-in" /></>],
  [PALE, <><circle cx="50" cy="36" r="17" fill={BLUE} /><path d="M18 86a32 27 0 0 1 64 0z" fill={BLUE} /><path className="slash" pathLength={1} d="M18 16 82 88" {...stroke(RED, 7)} /></>],
  [BLUE, <g className="heartbeat"><path d={SHIELD} fill={WHITE} /><Mark x={50} y={48} size={38} fill={BLUE} /></g>],
  [MID, <><path className="plug-in" d="M34 46V34a16 16 0 0 1 32 0v12" {...stroke(PALE, 8)} /><rect x="22" y="44" width="56" height="42" rx="9" fill={WHITE} /><Mark x={50} y={65} size={26} fill={BLUE} /></>],
];

export const FactPicture = ({ of }: { of: number }) => {
  const [color, picture] = factPictures[of - 1];
  return <Moving name="fact-picture"><svg viewBox="0 0 100 100"><path fill={color} d="M0 0h100v100H0z" />{picture}</svg></Moving>;
};

/** Next to the questions: a tile for each, which opens it. The questions themselves do the same for a keyboard. */
export function QuestionTiles({ open, choose }: { open: number; choose: (question: number) => void }) {
  return (
    <Moving name="tiles">
      {tiles.map(([color, picture], i) => (
        <button key={i} type="button" tabIndex={-1} title={t(`q.${i + 1}.q` as Parameters<typeof t>[0])} className={open === i + 1 ? "current" : undefined} style={{ background: color }} onClick={() => choose(i + 1)}>
          <svg viewBox={i ? "0 0 100 100" : "0 0 200 100"}>{picture}</svg>
        </button>
      ))}
    </Moving>
  );
}
