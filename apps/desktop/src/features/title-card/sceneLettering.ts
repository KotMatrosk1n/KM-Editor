/* SPDX-License-Identifier: GPL-3.0-only */

export const letteringWidth = 1080;
export const letteringHeight = 108;

export function drawTitleCardText(context: CanvasRenderingContext2D, text: string) {
  context.clearRect(0, 0, letteringWidth, letteringHeight);
  context.font = '700 64px Arial, sans-serif';
  context.letterSpacing = '13px';
  context.textAlign = 'center';
  context.direction = 'ltr';
  context.fillStyle = '#000';
  const { actualBoundingBoxAscent, actualBoundingBoxDescent } = context.measureText(text);
  context.fillText(text, letteringWidth / 2, (letteringHeight + actualBoundingBoxAscent - actualBoundingBoxDescent) / 2, 1010);
}

export async function packTitleCardText(text: string) {
  const canvas = document.createElement('canvas');
  canvas.width = letteringWidth;
  canvas.height = letteringHeight;
  const context = canvas.getContext('2d');
  if (!context) throw new Error('Could not draw the title card.');
  drawTitleCardText(context, text);
  const { data } = context.getImageData(0, 0, letteringWidth, letteringHeight);
  const mask = Uint8Array.from({ length: letteringWidth * letteringHeight }, (_, index) => data[index * 4 + 3]);
  const stream = new Blob([mask]).stream().pipeThrough(new CompressionStream('deflate'));
  const compressed = new Uint8Array(await new Response(stream).arrayBuffer());
  return btoa(Array.from(compressed, byte => String.fromCharCode(byte)).join(''));
}

export async function readTitleCardMask(encoded: string) {
  const compressed = Uint8Array.from(atob(encoded), character => character.charCodeAt(0));
  const stream = new Blob([compressed]).stream().pipeThrough(new DecompressionStream('deflate'));
  const mask = new Uint8Array(await new Response(stream).arrayBuffer());
  if (mask.length !== letteringWidth * letteringHeight) throw new Error('The title card mask has the wrong size.');
  const image = new ImageData(letteringWidth, letteringHeight);
  for (let index = 0; index < mask.length; index++) image.data[index * 4 + 3] = mask[index];
  return image;
}
