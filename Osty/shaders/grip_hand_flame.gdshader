shader_type canvas_item;

uniform float intensity : hint_range(0.0, 1.5) = 0.85;
uniform float render_scale = 1.0;

varying vec4 tint;

void vertex() {
	tint = COLOR;
}

float rounded_mask(sampler2D bones, vec2 point, vec2 radius) {
	float horizontal = max(texture(bones, point + vec2(radius.x, 0.0)).a,
		texture(bones, point - vec2(radius.x, 0.0)).a);
	float vertical = max(texture(bones, point + vec2(0.0, radius.y)).a,
		texture(bones, point - vec2(0.0, radius.y)).a);
	vec2 corner = radius * 0.68;
	float diagonal = max(max(texture(bones, point + corner).a, texture(bones, point - corner).a),
		max(texture(bones, point + vec2(corner.x, -corner.y)).a,
			texture(bones, point + vec2(-corner.x, corner.y)).a));
	return max(max(horizontal, vertical), max(diagonal, texture(bones, point).a));
}

float lattice(vec2 cell) {
	return fract(sin(dot(cell, vec2(127.1, 311.7))) * 43758.5453);
}

float swirls(vec2 point) {
	vec2 cell = floor(point);
	vec2 t = smoothstep(vec2(0.0), vec2(1.0), fract(point));
	float low = mix(lattice(cell), lattice(cell + vec2(1.0, 0.0)), t.x);
	float high = mix(lattice(cell + vec2(0.0, 1.0)), lattice(cell + vec2(1.0)), t.x);
	return mix(low, high, t.y);
}

void fragment() {
	vec2 pixel = TEXTURE_PIXEL_SIZE * render_scale;
	vec2 pos = UV / pixel;
	vec4 bone = texture(TEXTURE, UV);
	float flow = swirls(pos * vec2(0.055, 0.026) + vec2(0.11, 2.15) * TIME);
	float eddies = swirls(pos * vec2(0.113, 0.060) + vec2(-0.44, 3.5) * TIME);
	float wrist = smoothstep(0.53, 0.90, UV.y);

	// Sample back toward the palm to carry the main flame away from the bones.
	float outside = smoothstep(0.0, 0.32, abs(UV.x - 0.5)) * sign(UV.x - 0.5);
	float drift = (flow - 0.5) * 13.0 - outside * (6.0 + wrist * 5.0);
	float collar = rounded_mask(TEXTURE, UV, pixel * vec2(3.0, 3.0));
	float body = rounded_mask(TEXTURE, UV + pixel * vec2(drift, 7.0), pixel * vec2(10.0 + wrist * 6.0, 8.0));
	vec2 rising = vec2(drift + (flow - 0.5) * 10.0, 12.0 + eddies * 16.0) * pixel;
	float tongues = rounded_mask(TEXTURE, UV + rising, pixel * vec2(6.0, 7.0));
	float tall_tips = texture(TEXTURE, UV + rising + pixel * vec2(0.0, 10.0)).a;
	float field = max(collar, max(body * 0.76, tongues * (0.22 + flow * 0.78)));
	field = max(field, tall_tips * smoothstep(0.45, 0.85, flow) * 0.70);
	float feather = min(fwidth(field) * 0.25, 0.16);
	float coverage = smoothstep(0.14 - feather, 0.64 + feather, field);
	float fire_alpha = coverage * (0.72 + 0.13 * collar + 0.11 * wrist) * intensity;

	// Narrower samples pick out the inside of each flame, away from its feathered edge.
	float center = rounded_mask(TEXTURE, UV + pixel * vec2(drift * 0.82, 4.0), pixel * vec2(5.5 + wrist * 3.5, 5.5));
	float center_lick = texture(TEXTURE, UV + rising * 0.82).a;
	float depth = clamp(0.31 * field + 0.39 * center + 0.19 * collar + 0.11 * center_lick, 0.0, 1.0);
	vec3 outer = vec3(0.36, 0.86, 1.0);
	vec3 blue = vec3(0.09, 0.46, 0.96);
	vec3 inner = vec3(0.13, 0.16, 0.62);
	vec3 fire_color = mix(outer, blue, smoothstep(0.22, 0.65, depth));
	fire_color = mix(fire_color, inner, smoothstep(0.60, 1.0, depth));
	fire_color *= 0.86 + 0.14 * eddies;
	vec3 lit_bone = mix(bone.rgb, vec3(0.46, 0.74, 1.0), eddies * 0.035 * intensity);

	float behind = clamp(fire_alpha, 0.0, 1.0) * (1.0 - bone.a);
	float alpha = bone.a + behind;
	COLOR = vec4((lit_bone * bone.a + fire_color * behind) / max(alpha, 0.0001), alpha) * tint;
}
