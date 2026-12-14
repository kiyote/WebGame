import { Container, Sprite } from "pixi.js";
import type { Texture, Ticker } from "pixi.js";
import type { IAnimatedComponent } from "./IAnimatedComponent.js";

const AREA_PER_STAR = 10_000;
const MAX_STARS = 1_600;
const MAX_STAR_SIZE = 4;

export class StarfieldLayer extends Container implements IAnimatedComponent {
  private readonly starTexture: Texture;
  private readonly reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
  private extent = 0;
  private rotationRate = 0;
  private travelRate = 24;

  constructor(starTexture: Texture) {
    super();
    this.starTexture = starTexture;
    this.label = "Starfield";
    this.eventMode = "none";
  }

  get rotationDegreesPerSecond(): number {
    return this.rotationRate;
  }

  set rotationDegreesPerSecond(value: number) {
    if (!Number.isFinite(value)) throw new RangeError("Starfield rotation speed must be finite.");
    this.rotationRate = value;
  }

  get forwardPixelsPerSecond(): number {
    return this.travelRate;
  }

  set forwardPixelsPerSecond(value: number) {
    if (!Number.isFinite(value)) throw new RangeError("Starfield forward velocity must be finite.");
    this.travelRate = value;
  }

  update(ticker: Ticker): void {
    if (this.reducedMotion.matches) return;

    const seconds = ticker.deltaMS / 1_000;
    this.angle = (this.angle + this.rotationRate * seconds) % 360;
    const distance = this.travelRate * seconds;
    if (distance === 0 || this.extent === 0) return;

    const span = 2 * this.extent;
    for (const star of this.children) {
      // Local down is opposite the ship's heading, which turns with the layer.
      const y = star.y + distance;
      star.y = y >= -this.extent && y < this.extent
        ? y
        : ((y + this.extent) % span + span) % span - this.extent;
    }
  }

  layout(width: number, height: number): void {
    this.position.set(width / 2, height / 2);

    // Both wrap edges must stay offscreen at every rotation, including the sprite itself.
    const extent = Math.hypot(width, height) / 2 + MAX_STAR_SIZE;
    if (extent === this.extent) return;
    this.extent = extent;

    for (const star of this.removeChildren()) star.destroy();

    // Use the same sequence on resize so the pattern doesn't randomly reshuffle.
    let seed = 0xa57a;
    const sample = (): number => {
      seed = (Math.imul(seed, 1_664_525) + 1_013_904_223) >>> 0;
      return seed / 0x1_0000_0000;
    };
    const count = Math.min(MAX_STARS, Math.ceil((2 * extent) ** 2 / AREA_PER_STAR));
    for (let i = 0; i < count; i++) {
      const star = new Sprite(this.starTexture);
      star.anchor.set(0.5);
      star.position.set((2 * sample() - 1) * extent, (2 * sample() - 1) * extent);
      const size = 2 + sample() * (MAX_STAR_SIZE - 2);
      star.setSize(size);
      star.alpha = 0.35 + sample() * 0.55;
      switch (i % 12) {
        case 0: star.tint = 0x9fc8ff; break;
        case 1: star.tint = 0xffad86; break;
        case 2: star.tint = 0xffdc90; break;
      }
      this.addChild(star);
    }
  }
}
