import { Input } from "@pixi/ui";
import { Graphics, Rectangle } from "pixi.js";

const MESSAGE_LIMIT = 500;

export class ChatInput extends Input {
  private readonly background: Graphics;
  private readonly inputHeight: number;
  private readonly baseFontSize: number;
  private readonly submit: () => void;

  constructor(submit: () => void, width: number, height: number, fontSize: number) {
    const background = new Graphics().roundRect(0, 0, width, height, 6).fill("#111827").stroke("#4b5563");
    super({
      bg: background,
      textStyle: { fontFamily: "system-ui", fontSize, fill: "#f9fafb" },
      padding: 8,
      placeholder: "Type a message",
      maxLength: MESSAGE_LIMIT,
      addMask: true,
      inputAttributes: { "aria-label": "Chat message", enterkeyhint: "send" },
    });
    this.background = background;
    this.inputHeight = height;
    this.baseFontSize = fontSize;
    this.submit = submit;
    this.hitArea = new Rectangle(0, 0, width, height);
  }

  focus(): void {
    // Treat a Send press as part of editing, not an outside click that dismisses the keyboard.
    this.lastPressTime = performance.now();
    if (this.editing) {
      this.input?.focus();
    } else {
      this._startEditing();
    }
  }

  blur(): void {
    this.stopEditing();
  }

  setInputWidth(width: number): void {
    this.background.clear().roundRect(0, 0, width, this.inputHeight, 6).fill("#111827").stroke("#4b5563");
    this.hitArea = new Rectangle(0, 0, width, this.inputHeight);
    this.updateInputMaskSize();
    this.align();
  }

  setFontSize(fontSize: number): void {
    if (this.inputField) {
      this.inputField.style.fontSize = fontSize;
      if (this._cursor) this._cursor.height = this.inputField.height * 0.8;
    }
    if (this.placeholder) this.placeholder.style.fontSize = fontSize;
    this.padding = [fontSize > this.baseFontSize ? 4 : 8, 8];
    this.updateInputMaskSize();
    this.align();
  }

  protected override onKeyDown(event: KeyboardEvent): void {
    // The stock Enter handler ends editing; blur and Escape must not send.
    if (event.key === "Enter" && !event.metaKey && !event.ctrlKey) {
      if (!this.composing && !event.isComposing && event.keyCode !== 229) {
        event.preventDefault();
        this.submit();
      }
    } else {
      super.onKeyDown(event);
    }
  }
}
