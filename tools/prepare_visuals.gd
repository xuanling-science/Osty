extends SceneTree

const BATTLE_SCENE := "res://Osty/scenes/osty_battle.tscn"
const MERCHANT_SCENE := "res://Osty/scenes/osty_merchant.tscn"
const REST_SCENE := "res://Osty/scenes/osty_rest_site.tscn"
const SELECT_SCENE := "res://Osty/scenes/osty_character_select.tscn"
const ICON_SCENE := "res://Osty/scenes/osty_character_icon.tscn"
const PORTRAIT_RENDERER := "res://Osty/scenes/osty_portrait_renderer.tscn"
const ENERGY_SCENE := "res://Osty/scenes/osty_energy_counter.tscn"
const OSTY_RIG := "res://animations/monsters/osty/osty_skel_data.tres"
const ICON_TEXTURE := "res://Osty/icons/osty.ctex"
const ICON_OUTLINE := "res://Osty/icons/osty_outline.res"
const ARM_POINTING_SIZE := Vector2i(424, 1200)
const RELIC_OUTLINE_RADIUS := 3.0
const ALL_RELICS := [
	"phalanx_core", "spare_knuckle", "sharpened_phalanx", "fossil_marrow", "overclocked_bone_core",
	"strong_bone_glue", "returning_knuckle", "bone_abacus", "debt_collector_seal", "soulfire_phalanx_core",
	"bone_rubbing", "pawn_receipt"
]
const ANCIENT_PORTRAITS := ["osty_ossuary_decree.png", "osty_bone_rampage.png"]

var texture_tools: GDScript


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var tools_path: String = get_script().resource_path.get_base_dir().path_join(
		"../Osty/scenes/portrait_texture_tools.gd").simplify_path()
	texture_tools = load(tools_path)
	match args[0]:
		"portraits":
			if not _prepare_portraits(args[1], args[2]):
				quit(1)
				return
			if args.size() > 3 and DirAccess.dir_exists_absolute(args[3]):
				if not _prepare_portraits(args[3], args[2]):
					quit(1)
					return
		"items":
			if not _prepare_item_art(args[1], args[2]):
				quit(1)
				return
			for extra_idx in range(3, args.size()):
				if DirAccess.dir_exists_absolute(args[extra_idx]):
					if not _prepare_item_art(args[extra_idx], args[2]):
						quit(1)
						return
		"icons":
			if not _prepare_icons(args[1], args[2]):
				quit(1)
				return
		"audio":
			for file_name in DirAccess.get_files_at(args[1]):
				if file_name.get_extension() != "ogg":
					continue
				var stream := AudioStreamOggVorbis.load_from_file(args[1].path_join(file_name))
				if stream == null or ResourceSaver.save(stream, args[2].path_join(file_name.get_basename() + ".res")) != OK:
					_fail("Could not import audio " + file_name)
					return
		"verify":
			if not ProjectSettings.load_resource_pack(args[1], false):
				_fail("Could not mount the built mod pack.")
				return
			if not _verify_scene(BATTLE_SCENE, "Visuals",
					["idle_loop", "attack", "attack_poke", "hurt", "die", "dead_loop", "revive"], OSTY_RIG) or \
					not _verify_scene(MERCHANT_SCENE, "Visuals", ["idle_loop"], OSTY_RIG) or \
					not _verify_scene(REST_SCENE, "SpineSprite", ["overgrowth_loop", "hive_loop", "glory_loop"]):
				quit(1)
				return
			if not _verify_portraits(args[2], args[3]):
				quit(1)
				return
			if not _verify_selection():
				quit(1)
				return
			var energy := load(ENERGY_SCENE) as PackedScene
			var counter := energy.instantiate() if energy != null else null
			if counter == null or not counter.has_node("Label") or not counter.has_node("Layers/RotationLayers"):
				_fail("Could not instance the inherited energy scene.")
				return
			counter.free()
			if not load("res://Osty/shaders/grip_hand_flame.gdshader") is Shader:
				_fail("Could not load the Grip Hand flame shader.")
				return
			for path in args[4].split("\n", false):
				if not load(path) is AudioStreamOggVorbis:
					_fail("Could not load packed audio " + path)
					return
		_:
			_fail("Unexpected asset build action.")
			return
	quit()


func _prepare_portraits(source: String, output: String) -> bool:
	for file_name in DirAccess.get_files_at(source):
		if file_name.get_extension() != "png":
			continue
		# The full-height AncientPortrait control draws a 598 × 842 texture.
		var canvas := Vector2i(598, 842) if file_name in ANCIENT_PORTRAITS else Vector2i(375, 285)
		var artwork := Image.load_from_file(source.path_join(file_name))
		if artwork == null or artwork.is_empty():
			push_error("Could not load portrait " + file_name)
			return false
		var size := artwork.get_size()
		var crop_width := mini(size.x, size.y * canvas.x / canvas.y)
		var crop_height := mini(size.y, size.x * canvas.y / canvas.x)
		var crop_size := Vector2i(crop_width, crop_height)
		var offset := (size - crop_size) / 2
		if file_name == "colossus_form.png":
			offset.y = roundi((size.y - crop_height) * 0.04)
		var crop := artwork.get_region(Rect2i(offset, crop_size))
		crop.resize(canvas.x, canvas.y, Image.INTERPOLATE_LANCZOS)
		var asset_path := output.path_join(file_name.get_basename() + ".res")
		if ResourceSaver.save(ImageTexture.create_from_image(crop), asset_path, ResourceSaver.FLAG_COMPRESS) != OK:
			push_error("Could not save portrait " + asset_path)
			return false
	return true


func _verify_portraits(asset_list: String, stock_list: String) -> bool:
	var complete := true
	for path in (asset_list + "\n" + stock_list).split("\n", false):
		if not ResourceLoader.exists(path) or not load(path) is Texture2D:
			push_error("Could not load content texture " + path)
			complete = false
	if complete:
		print("Verified ", (asset_list + "\n" + stock_list).split("\n", false).size(), " content texture paths.")
	return complete


func _prepare_item_art(source: String, output: String) -> bool:
	for file_name in DirAccess.get_files_at(source):
		if file_name.get_extension() != "png":
			continue
		var icon := Image.load_from_file(source.path_join(file_name))
		if icon == null or icon.is_empty() or icon.get_used_rect().size == Vector2i.ZERO:
			push_error("Could not load item icon " + file_name)
			return false
		var name := file_name.get_basename()
		icon.convert(Image.FORMAT_RGBA8)
		var stock_size := name in ALL_RELICS
		if stock_size:
			for y in range(icon.get_height()):
				for x in range(icon.get_width()):
					if icon.get_pixel(x, y).a < 0.04:
						icon.set_pixel(x, y, Color.TRANSPARENT)
		var bounds := icon.get_used_rect()
		if not bounds.has_area():
			push_error("Item icon has no visible pixels " + file_name)
			return false
		icon = icon.get_region(bounds)
		# Leave room for the colored compendium outline inside the vanilla 85px canvas.
		var tile := _fit_item_art(icon, 85 if stock_size else 192, 77 if stock_size else 162)
		var outline := _make_relic_outline(tile) if stock_size else texture_tools.outline(tile) as Image
		var path := output.path_join(name)
		if not _save_texture(tile, path + ".res") or not _save_texture(outline, path + "_outline.res"):
			return false
		if stock_size and not _save_texture(_fit_item_art(icon, 256, 240), path + "_large.res"):
			return false
	return true


func _make_relic_outline(icon: Image) -> Image:
	var outline := Image.create_empty(icon.get_width(), icon.get_height(), false, Image.FORMAT_RGBA8)
	var size := icon.get_size()
	var radius := ceili(RELIC_OUTLINE_RADIUS)
	for dy in range(-radius, radius + 1):
		for dx in range(-radius, radius + 1):
			var offset := Vector2i(dx, dy)
			var weight := clampf(RELIC_OUTLINE_RADIUS + 0.5 - Vector2(offset).length(), 0.0, 1.0)
			if weight <= 0.0:
				continue
			for y in range(maxi(0, dy), mini(size.y, size.y + dy)):
				for x in range(maxi(0, dx), mini(size.x, size.x + dx)):
					var alpha := icon.get_pixel(x - dx, y - dy).a * weight
					if alpha > outline.get_pixel(x, y).a:
						outline.set_pixel(x, y, Color(1.0, 1.0, 1.0, alpha))
	return outline


func _fit_item_art(icon: Image, canvas: int, max_span: int) -> Image:
	var resized := icon.duplicate() as Image
	var ratio := float(max_span) / maxi(resized.get_width(), resized.get_height())
	resized.resize(roundi(resized.get_width() * ratio), roundi(resized.get_height() * ratio), Image.INTERPOLATE_LANCZOS)
	var tile := Image.create_empty(canvas, canvas, false, Image.FORMAT_RGBA8)
	tile.blit_rect(resized, Rect2i(Vector2i.ZERO, resized.get_size()), (tile.get_size() - resized.get_size()) / 2)
	return tile


func _prepare_icons(source: String, output: String) -> bool:
	var bone := _render_icon(source.path_join("bone_mass.png"), 192, 170)
	# Vanilla character_icon_*.png assets are 85x85 (used by Run History at KeepSize).
	var hud := _render_icon(source.path_join("osty.png"), 85, 77)
	if bone == null or hud == null:
		return false
	# All treasure-room poses share the same canvas, wrist position and flame tail.
	for pose in ["point", "paper", "rock", "scissors"]:
		var stem := "osty_" + str(pose)
		var arm := Image.load_from_file(source.path_join(stem + ".png"))
		if arm == null or arm.get_size() != ARM_POINTING_SIZE or not arm.detect_alpha() or not arm.get_used_rect().has_area():
			push_error("Expected a visible transparent %s for %s.png." % [str(ARM_POINTING_SIZE), stem])
			return false
		arm.convert(Image.FORMAT_RGBA8)
		if not texture_tools.save_png_ctex(arm, output.path_join(stem + ".ctex")):
			return false
	var grip_parts := Image.load_from_file(source.path_join("osty_grip_parts.png"))
	if grip_parts == null or grip_parts.get_size() != Vector2i(672, 432) or not grip_parts.detect_alpha():
		push_error("Expected the transparent 7×3 floating hand atlas (96×144 per cell).")
		return false
	grip_parts.convert(Image.FORMAT_RGBA8)
	if not texture_tools.save_png_ctex(grip_parts, output.path_join("osty_grip_parts.ctex")):
		return false
	# Character select fills its portrait texture from the selection scene at startup.
	var roster := Image.create_empty(208, 320, false, Image.FORMAT_RGBA8)
	return texture_tools.save_png_ctex(hud, output.path_join("osty.ctex")) and \
		texture_tools.save_png_ctex(roster, output.path_join("osty_roster.ctex")) and \
		_save_texture(_make_relic_outline(hud), output.path_join("osty_outline.res")) and \
		_save_texture(bone, output.path_join("bone_mass.res"))


func _render_icon(path: String, canvas: int = 192, max_span: int = 170) -> Image:
	var icon := Image.load_from_file(path)
	if icon == null or icon.is_empty() or not icon.detect_alpha():
		push_error("Could not load transparent icon " + path)
		return null
	icon.convert(Image.FORMAT_RGBA8)
	icon.resize(384, 384, Image.INTERPOLATE_LANCZOS)
	# Discard faint generation artifacts outside the painted silhouette before fitting the icon.
	for y in range(icon.get_height()):
		for x in range(icon.get_width()):
			if icon.get_pixel(x, y).a < 0.11:
				icon.set_pixel(x, y, Color.TRANSPARENT)
	var bounds := icon.get_used_rect()
	if not bounds.has_area():
		push_error("Icon has no visible pixels " + path)
		return null
	icon = icon.get_region(bounds)
	var ratio := float(max_span) / maxi(bounds.size.x, bounds.size.y)
	icon.resize(roundi(bounds.size.x * ratio), roundi(bounds.size.y * ratio), Image.INTERPOLATE_LANCZOS)
	var tile := Image.create_empty(canvas, canvas, false, Image.FORMAT_RGBA8)
	tile.blit_rect(icon, Rect2i(Vector2i.ZERO, icon.get_size()), (tile.get_size() - icon.get_size()) / 2)
	return tile


func _save_texture(artwork: Image, path: String) -> bool:
	if ResourceSaver.save(ImageTexture.create_from_image(artwork), path, ResourceSaver.FLAG_COMPRESS) == OK:
		return true
	push_error("Could not save texture " + path)
	return false


func _verify_selection() -> bool:
	var scene := load(SELECT_SCENE) as PackedScene
	var icon_scene := load(ICON_SCENE) as PackedScene
	var portrait_scene := load(PORTRAIT_RENDERER) as PackedScene
	if scene == null or icon_scene == null or portrait_scene == null:
		return false
	var preview := scene.instantiate() as Control
	var icon := icon_scene.instantiate() as TextureRect
	var backdrop := preview.get_node("Backdrop") as Control
	var spine := backdrop.get_node("SpineSprite") as SpineSprite
	var complete := preview.get_script() != null and spine.skeleton_data_res != null and \
		spine.skeleton_data_res.get_animations().size() > 0 and spine.has_node("OstyFireSlot") and \
		icon != null and _verify_character_icon(icon.texture)
	preview.free()
	icon.free()
	if complete:
		print("Verified the runtime portrait renderer, selection scene and typed character icon.")
	return complete


func _verify_character_icon(texture: Texture2D) -> bool:
	var outline := load(ICON_OUTLINE) as Texture2D
	if not texture is CompressedTexture2D or texture.resource_path != ICON_TEXTURE or \
			texture.get_size() != Vector2(85, 85) or \
			outline == null or outline.get_size() != texture.get_size():
		push_error("Invalid character icon or outline resource.")
		return false
	var pixels := texture.get_image()
	var border := outline.get_image()
	var bounds := pixels.get_used_rect()
	if not pixels.detect_alpha() or not bounds.has_area() or not border.get_used_rect().encloses(bounds):
		push_error("Missing character icon art or matching outline.")
		return false
	return true


func _verify_scene(path: String, sprite_path: NodePath, animations: Array[String], rig_path := "") -> bool:
	var scene := load(path) as PackedScene
	if scene == null:
		push_error("Could not load " + path)
		return false
	var instance := scene.instantiate()
	if path == BATTLE_SCENE:
		var player = instance.get_node_or_null("CardMotion")
		if not player or not player.has_method("play_card") or not player.has_method("is_acting"):
			push_error("Osty card motion controller missing")
			instance.free()
			return false
	var sprite := instance.get_node_or_null(sprite_path)
	var data: Resource = sprite.get("skeleton_data_res") if sprite != null else null
	var complete: bool = data != null and data.call("is_skeleton_data_loaded")
	if complete:
		for animation in animations:
			if data.call("find_animation", animation) == null:
				push_error("Missing Spine animation %s in %s" % [animation, path])
				complete = false
	if complete and not rig_path.is_empty():
		complete = data.resource_path == rig_path and sprite.has_node("Flame")
	instance.free()
	if complete:
		print("Verified ", path, " ", animations)
	else:
		push_error("Unusable skeleton or texture in " + path)
	return complete


func _fail(message: String) -> void:
	push_error(message)
	quit(1)
