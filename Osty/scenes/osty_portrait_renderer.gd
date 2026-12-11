extends Node

const TextureTools := preload("res://Osty/scenes/portrait_texture_tools.gd")
const ROSTER_TEXTURE := preload("res://Osty/icons/osty_roster.ctex")
const ROSTER_CROP := Rect2i(1112, 9, 688, 1058)


func _ready() -> void:
	var roster: SubViewport = $RosterViewport
	var selection: SpineSprite = $RosterViewport/Selection/Backdrop/SpineSprite
	var roster_state := selection.get_animation_state()
	if roster_state == null:
		push_error("Could not initialize Osty's portrait scene.")
		roster.queue_free()
		queue_free()
		return
	var roster_track := roster_state.set_animation("animation", false, 0)
	roster_track.set_track_time(1.2)
	roster_state.set_time_scale(0.0)
	selection.update_skeleton(0.0)
	roster.render_target_update_mode = SubViewport.UPDATE_ONCE
	await RenderingServer.frame_post_draw
	if not is_instance_valid(roster):
		queue_free()
		return

	var roster_frame := roster.get_texture().get_image()
	roster.queue_free()
	if roster_frame == null or roster_frame.is_empty():
		push_error("Could not render Osty's selection portrait.")
		queue_free()
		return
	var crop := roster_frame.get_region(ROSTER_CROP)
	crop.resize(ROSTER_TEXTURE.get_width(), ROSTER_TEXTURE.get_height(), Image.INTERPOLATE_LANCZOS)
	# Update the texture in place so the character select buttons keep their reference.
	var path := "user://osty_roster_%s_%s.ctex" % [OS.get_process_id(), Time.get_ticks_usec()]
	if not TextureTools.save_png_ctex(crop, path):
		queue_free()
		return
	var result := ROSTER_TEXTURE.load(path)
	DirAccess.remove_absolute(path)
	if result != OK:
		push_error("Could not update Osty's selection portrait.")
		queue_free()
		return
	print("[Osty] Rendered the selection crop.")
	queue_free()
