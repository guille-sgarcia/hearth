/**
 * The body's distance field, baked off the main thread: a person's skin in, the field and its
 * softened copy (the one clothes are cut from) out, as transferred arrays. The look editor and
 * the game's start build people while the screen keeps drawing.
 */
import { ball, meshDistanceField, smoothField } from "./person";
import type { V3 } from "./field";

export type FieldJob = {
  id: number;
  positions: Float32Array;
  normals: Float32Array;
  triangles: Uint32Array;
  min: V3;
  max: V3;
  cell: number;
  band: number;
  balls: { c: V3; r: number }[];
  soften: number;
};

const scope = self as unknown as { onmessage: ((event: MessageEvent<FieldJob>) => void) | null; postMessage: (message: unknown, transfer: Transferable[]) => void };
scope.onmessage = (event) => {
  const job = event.data;
  const closers = job.balls.map(({ c, r }) => ball(c, r));
  const field = meshDistanceField({ positions: job.positions, normals: job.normals, triangles: job.triangles }, job.min, job.max, job.cell, closers, job.band);
  const soft = smoothField(field, job.soften);
  scope.postMessage({ id: job.id, field, soft }, [field.data.buffer, soft.data.buffer]);
};
