import type { Ticker } from "pixi.js";

export interface IAnimatedComponent {
  update(ticker: Ticker): void;
}
