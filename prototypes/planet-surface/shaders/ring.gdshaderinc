// A ring's look across it, the same for every ring drawn (the ground's sky, the orbit's globe, space): r runs from 0 at its
// inner edge to 1 at its outer (its body's record's), seed its bands' seed in its record (0 to 1). x: how much of it there is (its
// widest gap and its feathered edges let through what is behind); y: its tone, lighter and darker bands of rock or ice.
vec2 ring_look(float r, float seed) {
	if (r <= 0.0 || r >= 1.0) return vec2(0.0);
	float turn = (seed - 0.5) * 6.2832;
	float bands = 0.55 + 0.25 * sin(r * (50.0 + 22.0 * seed) + turn) + 0.2 * sin(r * (19.0 + 8.0 * seed) + 1.0 + turn);
	float gap = smoothstep(0.0, 0.02, abs(r - (0.5 + 0.24 * seed))) * smoothstep(0.0, 0.05, r) * smoothstep(1.0, 0.94, r);
	return vec2(gap * mix(0.95, 1.0, clamp(bands, 0.0, 1.0)), (0.45 + 0.55 * clamp(bands, 0.0, 1.0)) * (0.8 + 0.3 * bands));
}
