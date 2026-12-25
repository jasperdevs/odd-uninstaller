/** Round things that fall, roll and lie on each other. Lengths are in CSS pixels, times in seconds. */
export type Body = { x: number; y: number; angle: number; vx: number; vy: number; spin: number; r: number; art: number; fromX: number; fromY: number; fromAngle: number };

const GRAVITY = 2400, STEPS = 4, ROUNDS = 3, GRIP = 0.9, FASTEST = 2600;

export class Pile {
  bodies: Body[] = [];
  width = 0;
  height = 0;

  drop(x: number, y: number, r: number, art: number) {
    const angle = (Math.random() - 0.5) * 1.6;
    this.bodies.push({ x, y, r, art, angle, vx: (Math.random() - 0.5) * 90, vy: 300, spin: (Math.random() - 0.5) * 5, fromX: x, fromY: y, fromAngle: angle });
  }

  at(x: number, y: number) {
    return this.bodies.filter((body) => Math.hypot(body.x - x, body.y - y) < body.r * 1.25).pop() ?? null;
  }

  /** A broom that goes past a point, this fast: it takes along what is near, and lifts it a little. */
  sweep(x: number, y: number, vx: number, vy: number, reach: number) {
    for (const body of this.bodies) {
      const near = 1 - Math.hypot(body.x - x, body.y - y) / reach;
      if (near <= 0) continue;
      body.vx += (vx - body.vx) * near;
      body.vy += (vy - Math.abs(vx) * 0.45 - body.vy) * near;
      body.spin += (vx / body.r) * near * 0.4;
    }
  }

  /** Moves everything on. Returns how fast the fastest one still is. */
  step(seconds: number) {
    const h = seconds / STEPS;
    let fastest = 0;
    for (let step = 0; step < STEPS; step++) {
      for (const body of this.bodies) {
        body.fromX = body.x;
        body.fromY = body.y;
        body.fromAngle = body.angle;
        body.vy += GRAVITY * h;
        body.x += body.vx * h;
        body.y += body.vy * h;
        body.angle += body.spin * h;
      }
      for (let round = 0; round < ROUNDS; round++) this.separate();
      for (const body of this.bodies) {
        body.vx = (body.x - body.fromX) / h;
        body.vy = (body.y - body.fromY) / h;
        body.spin = ((body.angle - body.fromAngle) / h) * 0.995;
        const speed = Math.hypot(body.vx, body.vy), slower = Math.min(1, FASTEST / (speed || 1)) * 0.998;
        body.vx *= slower;
        body.vy *= slower;
        fastest = Math.max(fastest, speed);
      }
    }
    return fastest;
  }

  private separate() {
    const { bodies, width, height } = this;
    for (let i = 0; i < bodies.length; i++) {
      const a = bodies[i];
      for (let j = i + 1; j < bodies.length; j++) {
        const b = bodies[j], reach = a.r + b.r, dx = b.x - a.x, dy = b.y - a.y;
        if (dx > reach || dx < -reach || dy > reach || dy < -reach) continue;
        const far = Math.hypot(dx, dy) || 0.01;
        if (far < reach) touch(a, b, dx / far, dy / far, reach - far);
      }
      if (a.y + a.r > height) touch(a, null, 0, 1, a.y + a.r - height);
      if (a.x < a.r) touch(a, null, -1, 0, a.r - a.x);
      if (a.x + a.r > width) touch(a, null, 1, 0, a.x + a.r - width);
    }
  }
}

/** Pushes two that overlap apart, and lets them grip each other so they roll. Without a second one it is the floor or a side. */
function touch(a: Body, b: Body | null, nx: number, ny: number, depth: number) {
  const free = b ? 2 : 1;
  const push = depth / free, tx = -ny, ty = nx;
  a.x -= nx * push;
  a.y -= ny * push;
  let slide = (a.x - a.fromX) * tx + (a.y - a.fromY) * ty + (a.angle - a.fromAngle) * a.r;
  if (b) {
    b.x += nx * push;
    b.y += ny * push;
    slide -= (b.x - b.fromX) * tx + (b.y - b.fromY) * ty - (b.angle - b.fromAngle) * b.r;
  }
  const most = GRIP * depth, hold = Math.max(-most, Math.min(most, slide / (3 * free)));
  a.x -= tx * hold;
  a.y -= ty * hold;
  a.angle -= (2 * hold) / a.r;
  if (b) {
    b.x += tx * hold;
    b.y += ty * hold;
    b.angle -= (2 * hold) / b.r;
  }
}
