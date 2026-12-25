import { PlaybackButton, usePlayback } from "./Playback";
import { featureText, pictureOf, type Feature } from "../data/features";

/** The button to stop it is on everything that moves, and "always" where the page goes on by itself. */
type Props = { feature: Feature; always?: boolean; onLoad?: () => void };

export default function FeaturePicture({ feature, always, onLoad }: Props) {
  const playback = usePlayback();
  const title = featureText(feature, "t");
  return (
    <div className="picture">
      <img src={pictureOf(feature, playback.playing)} alt={title} width={1200} height={800} loading="lazy" decoding="async" onLoad={onLoad} />
      {(feature.ms || always) && <PlaybackButton {...playback} about={title} />}
    </div>
  );
}
