extends Control

const OstySpine := preload("res://Osty/scenes/osty_selection_spine.gd")


func _ready() -> void:
	var backdrop := $Backdrop
	var spine: SpineSprite = $Backdrop/SpineSprite
	backdrop.get_node("TextureRect").mouse_filter = MOUSE_FILTER_IGNORE
	spine.get_node("HeadFireSlot").hide()
	var fire: TextureRect = spine.get_node("OstyFireSlot/TextureRect")
	fire.mouse_filter = MOUSE_FILTER_IGNORE
	fire.position += Vector2(-380.0, -300.0)
	spine.scale *= 1.22
	spine.position = Vector2(465.0, -120.0)
	OstySpine.show_only_osty(spine)
