import { Container } from "pixi.js";
import type { Ticker } from "pixi.js";
import type { IAnimatedComponent } from "./IAnimatedComponent.js";

const SCREEN_WIDTH = 360;
const SCREEN_HEIGHT = 288;

function isAnimatedComponent(component: Container): component is Container & IAnimatedComponent {
  return "update" in component && typeof component.update === "function";
}

export class UIScreen extends Container {
  private readonly animatedComponents = new Set<IAnimatedComponent>();

  constructor() {
    super();
    this.label = "UI screen";
  }

  attach(component: Container): void {
    this.addChild(component);

    if (isAnimatedComponent(component)) {
      this.animatedComponents.add(component);
    }
  }

  detach(component: Container): void {
    this.removeChild(component);

    if (isAnimatedComponent(component)) {
      this.animatedComponents.delete(component);
    }
  }

  update(ticker: Ticker): void {
    for (const component of this.animatedComponents) {
      component.update(ticker);
    }
  }

  setVisible(visible: boolean): void {
    this.visible = visible;
  }

  toggleVisibility(): void {
    this.visible = !this.visible;
  }

  layout(screenWidth: number, screenHeight: number): void {
    const scale = Math.max(0, Math.min(1, (screenWidth - 32) / SCREEN_WIDTH, (screenHeight - 32) / SCREEN_HEIGHT));

    this.scale.set(scale);
    this.position.set((screenWidth - SCREEN_WIDTH * scale) / 2, (screenHeight - SCREEN_HEIGHT * scale) / 2);
  }
}
