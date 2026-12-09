shader_type canvas_item;

uniform float intensity : hint_range(0.0, 1.5) = 0.85;

varying vec4 tint;

void vertex() {
	tint = COLOR;
}

float cross_mask(sampler2D bones, vec2 point, vec2 radius) {
	float horizontal = max(texture(bones, point + vec2(radius.x, 0.0)).a,
		texture(bones, point - vec2(radius.x, 0.0)).a);
	float vertical = max(texture(bones, point + vec2(0.0, radius.y)).a,
		texture(bones, point - vec2(0.0, radius.y)).a);
	return max(horizontal, vertical);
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
	vec2 pixel = TEXTURE_PIXEL_SIZE;
	vec2 pos = UV / pixel;
	vec4 bone = texture(TEXTURE, UV);
	float flow = swirls(pos * vec2(0.054, 0.038) + vec2(0.11, 2.3) * TIME);
	float eddies = swirls(pos * vec2(0.114, 0.093) + vec2(-0.44, 4.4) * TIME);

	// The live bone mask anchors both the close blue rim and the rising tongues of flame.
	float collar = cross_mask(TEXTURE, UV, pixel * vec2(3.0, 3.0));
	float body = cross_mask(TEXTURE, UV + pixel * vec2((flow - 0.5) * 5.0, 3.0),
		pixel * vec2(7.0, 6.0));
	vec2 rising = vec2((flow - 0.5) * 18.0, 10.0 + eddies * 9.0) * pixel;
	float tongues = cross_mask(TEXTURE, UV + rising, pixel * vec2(4.0, 6.5));
	float tall_tips = texture(TEXTURE, UV + rising + pixel * vec2(0.0, 8.0)).a;
	float field = max(collar, max(body * 0.82, tongues * (0.24 + flow * 0.76)));
	field = max(field, tall_tips * smoothstep(0.5, 0.87, flow) * 0.63);
	float coverage = smoothstep(0.19, 0.59, field);
	float fire_alpha = coverage * (0.52 + 0.32 * collar) * intensity;

	vec3 inner = vec3(0.025, 0.12, 0.29);
	vec3 outer = vec3(0.16, 0.62, 1.0);
	float edge = coverage * (1.0 - smoothstep(0.6, 1.0, field));
	float blue_edge = clamp(edge * 1.16 + collar * (0.36 + eddies * 0.22), 0.0, 1.0);
	vec3 fire_color = mix(inner, outer, blue_edge);
	vec3 lit_bone = mix(bone.rgb, vec3(0.32, 0.7, 1.0), eddies * 0.055 * intensity);

	float behind = clamp(fire_alpha, 0.0, 1.0) * (1.0 - bone.a);
	float alpha = bone.a + behind;
	COLOR = vec4((lit_bone * bone.a + fire_color * behind) / max(alpha, 0.0001), alpha) * tint;
}
