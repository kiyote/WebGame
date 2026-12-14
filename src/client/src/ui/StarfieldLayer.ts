import { Container, Sprite } from "pixi.js";
import type { Texture, Ticker } from "pixi.js";
import type { IAnimatedComponent } from "./IAnimatedComponent.js";

const AREA_PER_STAR = 10_000;
const MAX_STARS = 1_600;
const DEGREES_PER_SECOND = 1;

export class StarfieldLayer extends Container implements IAnimatedComponent {
  private readonly starTexture: Texture;
  private readonly reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");
  private radius = 0;

  constructor(starTexture: Texture) {
    super();
    this.starTexture = starTexture;
    this.label = "Starfield";
    this.eventMode = "none";
  }

  update(ticker: Ticker): void {
    if (!this.reducedMotion.matches) {
      this.angle = (this.angle + DEGREES_PER_SECOND * ticker.deltaMS / 1_000) % 360;
    }
  }

  layout(width: number, height: number): void {
    this.position.set(width / 2, height / 2);

    // Cover the viewport corners at any rotation about the origin.
    const radius = Math.hypot(width, height) / 2;
    if (radius === this.radius) return;
    this.radius = radius;

    for (const star of this.removeChildren()) star.destroy();

    // Use the same sequence on resize so the pattern doesn't randomly reshuffle.
    let seed = 0xa57a;
    const sample = (): number => {
      seed = (Math.imul(seed, 1_664_525) + 1_013_904_223) >>> 0;
      return seed / 0x1_0000_0000;
    };
    const count = Math.min(MAX_STARS, Math.ceil(Math.PI * radius ** 2 / AREA_PER_STAR));
    for (let i = 0; i < count; i++) {
      const angle = sample() * Math.PI * 2;
      const distance = Math.sqrt(sample()) * radius;
      const star = new Sprite(this.starTexture);
      star.anchor.set(0.5);
      star.position.set(Math.cos(angle) * distance, Math.sin(angle) * distance);
      const size = 2 + sample() * 2;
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
