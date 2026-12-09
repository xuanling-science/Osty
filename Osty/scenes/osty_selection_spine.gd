extends RefCounted

const OSTY_SLOTS := [
	"osty_fire_slot", "osty_outline", "osty_finger_outline",
	"palm", "thumb", "index", "middle", "ring", "pinky",
]


static func show_only_osty(spine: SpineSprite) -> void:
	var hidden_slots: Array[SpineSlot] = []
	for slot in spine.get_skeleton().get_slots():
		if slot.get_data().get_name() not in OSTY_SLOTS:
			hidden_slots.append(slot)

	_hide_slots(hidden_slots)
	# Spine's animation can reset slot colors as it poses the hand.
	spine.before_world_transforms_change.connect(
		func(_sprite: SpineSprite) -> void: _hide_slots(hidden_slots)
	)


static func _hide_slots(slots: Array[SpineSlot]) -> void:
	for slot in slots:
		slot.set_color(Color.TRANSPARENT)
