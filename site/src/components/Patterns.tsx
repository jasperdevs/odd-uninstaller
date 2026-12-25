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

const COLOR = "var(--brand-solid)", DEEP = "var(--brand-dark)", MID = "var(--brand-light)", PALE = "var(--brand-faint)", WHITE = "#fff", RED = "#ff5a4f", BLACK = "#14171a";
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
  <svg viewBox="0 0 420 185" preserveAspectRatio="xMidYMid slice"><path fill={COLOR} d="M0 0h420v185H0z" />{children}</svg>
);

const Large = () => <i><svg viewBox="16 16 480 480"><path d={LOGO} fill="currentColor" fillRule="evenodd" /></svg></i>;

/** A large, faint logo that runs from one part of the home page into the next, behind everything. Now and then it sweeps. */
export const BigLogo = ({ at }: { at: "start" | "into-features" | "into-comparison" | "into-about" }) => <Moving name={`big-logo ${at}`}><Large /></Moving>;

/** The same on the other pages, cut off by an edge. */
export const Backdrop = ({ of }: { of: "low" | "left" | "peek" | "roll" }) => <Moving name={`backdrop ${of}`}><Large /></Moving>;

/** Behind the first and the last thing the home page says: two large logos, and what sweeps past them now and then. */
export const Swept = () => <Moving name="swept"><i /><i /><b /></Moving>;

const DIAMOND = "M50 24 76 50 50 76 24 50z";

/** A row of apps. They are swept away, and swept back into their places. */
export function SweptLine() {
  const row = (app: ReactNode) => <div>{range(27).map((i) => <svg key={i} viewBox="0 0 100 100">{app}</svg>)}</div>;
  return (
    <Moving name="swept-line">
      {row(<rect x="3" y="3" width="94" height="94" rx="24" {...stroke(MID, 5)} strokeDasharray="13 12" />)}
      {row(<><rect width="100" height="100" rx="26" fill="var(--brand-pale)" /><path d={DIAMOND} fill={PALE} /></>)}
      <b />
    </Moving>
  );
}

const FOLDER = "M-24-15a6 6 0 0 1 6-6h12l7 8h17a6 6 0 0 1 6 6v22a6 6 0 0 1-6 6h-36a6 6 0 0 1-6-6z";
const OWN = [0, 2, 3, 5];

/** About the name: it goes past rows of folders, and takes only those of the app. */
export function OddOneOut() {
  const across = (i: number) => i * 84 + 56, down = (j: number) => j * 84 + 50, row = 1;
  return (
    <Moving name="odd-one">
      <svg viewBox="0 0 616 352">
        <path fill={COLOR} d="M0 0h616v352H0z" />
        {range(7).flatMap((i) => range(4).map((j) => (
          <g key={`${i} ${j}`} transform={`translate(${across(i)} ${down(j)})`}>
            {j === row && OWN.includes(i)
              ? <path className={i < 4 ? "taken gone" : "taken"} style={wait((across(i) + 70) / 756 * 3.6)} d={FOLDER} fill={WHITE} />
              : <path d={FOLDER} fill="var(--brand-pale)" />}
          </g>
        )))}
        <g className="goes-past"><Mark x={across(4)} y={down(row)} size={104} className="leans" outline={COLOR} /></g>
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
    {range(4).flatMap((j) => range(9).map((i) => i < [9, 7, 8, 5][j] && <Mark key={`${i} ${j}`} x={i * 44 + 34} y={j * 42 + 30} size={32} fill={i ? "var(--brand-soft)" : WHITE} />))}
    {[[2, 0, 3], [1, 1, 5], [4, 2, 4], [1, 3, 3]].map(([i, j, long], n) => (
      <rect key={n} className="cover" style={wait(n * 0.55)} x={i * 44 + 14} y={j * 42 + 12} width={long * 44 - 2} height="36" rx="3" fill={BLACK} />
    ))}
  </Panel>
);

/** A page that is not there: something sweeps over all of them, and one is missing. */
const Searching = () => (
  <Panel>
    <defs><linearGradient id="light"><stop stopColor="#fff" stopOpacity="0" /><stop offset="1" stopColor="#fff" stopOpacity="0.5" /></linearGradient></defs>
    {range(7).flatMap((i) => range(3).map((j) => !(i === 4 && j === 1) && <Mark key={`${i} ${j}`} x={i * 58 + 36} y={j * 56 + 37} size={42} fill={(i + j) % 2 ? MID : "var(--brand-soft)"} />))}
    <circle className="pulse" cx="268" cy="93" r="20" {...stroke(WHITE, 4)} strokeDasharray="9 8" />
    <g className="search"><path d="M-90-10H46L0 195h-136z" fill="url(#light)" /></g>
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
  [COLOR, <>{["10", "11"].map((n, i) => <g key={n} className="hop" style={wait(i * 0.5)}><Mark x={52 + i * 96} y={50} size={88} /><text x={52 + i * 96} y={62} fontSize="15" fill={COLOR} {...words}>{n}</text></g>)}</>],
  [PALE, <><path d={SHIELD} fill={COLOR} /><path className="slash" pathLength={1} d="m34 50 12 13 21-26" {...stroke(WHITE, 8)} /></>],
  [DEEP, <><rect className="drop-in" x="36" y="26" width="28" height="28" rx="6" fill="var(--brand-pale)" />{bin}</>],
  [MID, <><path d="M20 56v26h60V56" {...stroke(PALE)} /><rect className="go-up" x="36" y="46" width="28" height="28" rx="6" fill={WHITE} /></>],
  [WHITE, <><rect x="17" y="17" width="66" height="66" rx="14" {...stroke("var(--brand-soft)", 6)} /><text className="pulse" x="50" y="53" fontSize="46" fill={COLOR} {...words}>?</text></>],
  [PALE, <><path d="M16 66a34 34 0 0 1 68 0" {...stroke(COLOR, 8)} /><path className="stay-in" d="M50 66 50 40" {...stroke(RED, 6)} /></>],
  [COLOR, <><Mark x={50} y={70} size={40} />{[14, 25, 36].map((r, i) => <path key={r} className="vanish" style={wait(-i * 0.15)} d={`M${50 - r} ${52 - r * 0.45}A${r * 1.25} ${r * 1.25} 0 0 1 ${50 + r} ${52 - r * 0.45}`} {...stroke(PALE)} />)}<path className="slash" pathLength={1} d="M22 14 78 86" {...stroke(RED, 6)} /></>],
  [BLACK, <><path d="m16 34 16 16-16 16" {...stroke("var(--brand-soft)", 7)} /><path className="blink" d="M42 68h18" {...stroke(WHITE, 7)} /><Mark x={72} y={42} size={34} className="appear" /></>],
  [MID, <><path d="M34 46V34a16 16 0 0 1 32 0v12" {...stroke(PALE, 8)} /><rect x="22" y="44" width="56" height="42" rx="9" fill={WHITE} /><circle className="pulse" cx="50" cy="65" r="8" fill={COLOR} /></>],
  [PALE, <><rect x="14" y="20" width="72" height="60" rx="8" fill={WHITE} /><path d="M14 36h72" {...stroke(COLOR, 4)} /><path className="pulse" d="m40 48 20 20m0-20L40 68" {...stroke(RED, 6)} /></>],
  [DEEP, <><g className="around"><path d="M50 12a38 38 0 0 1 38 38M50 88a38 38 0 0 1-38-38" {...stroke("var(--brand-soft)", 6)} /><path d="m78 42 10 10 9-11M22 58 12 48 3 59" {...stroke("var(--brand-soft)", 6)} /></g><Mark x={50} y={50} size={40} /></>],
  [COLOR, <><path className="stay-in" d="M94 18h52a12 12 0 0 1 12 12v24a12 12 0 0 1-12 12h-30l-16 15V66h-6a12 12 0 0 1-12-12V30a12 12 0 0 1 12-12z" fill={PALE} /><path className="slash" pathLength={1} d="M100 36h40M100 50h24" {...stroke(COLOR, 6)} /><path d="M184 34h34a12 12 0 0 1 12 12v18a12 12 0 0 1-12 12h-4v13L200 76h-16a12 12 0 0 1-12-12V46a12 12 0 0 1 12-12z" fill={WHITE} /><Mark x={201} y={55} size={34} fill={COLOR} /></>],
];

/** What each fact is about, in the same order. */
const factPictures: [string, ReactNode][] = [
  [DEEP, <>{[24, 44, 64].map((y, i) => <path key={y} className="slash" pathLength={1} style={wait(i * 0.12)} d={`M12 ${y + 6}h${[30, 20, 34][i]}`} {...stroke("var(--brand-soft)", 6)} />)}<Mark x={64} y={50} size={56} className="stay-in" /></>],
  [COLOR, <g className="heartbeat"><path d="M50 87C22 68 10 53 10 36a21 21 0 0 1 40-9 21 21 0 0 1 40 9c0 17-12 32-40 51z" fill={WHITE} /><Mark x={50} y={47} size={40} fill={COLOR} /></g>],
  [BLACK, <><path d="M34 26 12 50l22 24M66 26l22 24-22 24" {...stroke(PALE, 8)} /><Mark x={50} y={50} size={34} className="stay-in" /></>],
  [PALE, <><path d="M50 18H20a8 8 0 0 0-8 8v48a8 8 0 0 0 8 8h30z" fill={WHITE} /><path d="M50 18h30a8 8 0 0 1 8 8v48a8 8 0 0 1-8 8H50z" fill={BLACK} /><Mark x={50} y={50} size={42} fill="var(--brand-pale)" className="half-turn" /></>],
  [MID, <><rect x="10" y="17" width="80" height="54" rx="7" fill={WHITE} /><path d="M50 72v12m-17 0h34" {...stroke(WHITE, 6)} /><Mark x={50} y={44} size={42} fill={COLOR} className="stay-in" /></>],
  [PALE, <><circle cx="50" cy="36" r="17" fill={COLOR} /><path d="M18 86a32 27 0 0 1 64 0z" fill={COLOR} /><path className="slash" pathLength={1} d="M18 16 82 88" {...stroke(RED, 7)} /></>],
];

export const FactPicture = ({ of }: { of: number }) => {
  const [color, picture] = factPictures[of - 1];
  return <Moving name="fact-picture"><svg viewBox="0 0 100 100"><path fill={color} d="M0 -50h100v200H0z" />{picture}</svg></Moving>;
};

/** Next to the questions: a tile for each, which opens it. The questions themselves do the same for a keyboard. */
export function QuestionTiles({ open, choose }: { open: number; choose: (question: number) => void }) {
  return (
    <Moving name="tiles">
      {tiles.map(([color, picture], i) => (
        <button key={i} type="button" tabIndex={-1} title={t(`q.${i + 1}.q` as Parameters<typeof t>[0])} className={open === i + 1 ? "current" : undefined} style={{ background: color }} onClick={() => choose(i + 1)}>
          <svg viewBox={i === 0 ? "0 0 200 100" : i === tiles.length - 1 ? "0 0 312 100" : "0 0 100 100"}>{picture}</svg>
        </button>
      ))}
    </Moving>
  );
}
