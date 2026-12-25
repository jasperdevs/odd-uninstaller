import { PlaybackButton, type usePlayback } from "./Playback";
import { featureText, type Feature } from "../data/features";

type Props = { feature: Feature; playback?: ReturnType<typeof usePlayback>; onLoad?: () => void };

export default function FeaturePicture({ feature, playback, onLoad }: Props) {
  const title = featureText(feature, "t");
  return (
    <div className="picture">
      <img src={`${import.meta.env.BASE_URL}assets/site/${feature.id}.webp`} alt={title} width={1200} height={800} loading="lazy" decoding="async" onLoad={onLoad} />
      {playback && <PlaybackButton {...playback} about={title} />}
    </div>
  );
}
