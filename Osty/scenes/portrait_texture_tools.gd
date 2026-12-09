extends RefCounted


static func save_png_ctex(icon: Image, path: String) -> bool:
	var file := FileAccess.open(path, FileAccess.WRITE)
	if file == null:
		push_error("Could not save compressed character texture " + path)
		return false
	# Godot 4 GST2 texture with a single losslessly compressed PNG and no mipmaps.
	file.store_buffer("GST2".to_ascii_buffer())
	for value in [1, icon.get_width(), icon.get_height(), 0, 0xffffffff, 0, 0, 0, 1]:
		file.store_32(value)
	file.store_16(icon.get_width())
	file.store_16(icon.get_height())
	file.store_32(0)
	file.store_32(icon.get_format())
	var png := "PNG ".to_ascii_buffer() + icon.save_png_to_buffer()
	file.store_32(png.size())
	file.store_buffer(png)
	file.close()
	return true


static func outline(icon: Image) -> Image:
	var silhouette := Image.create_empty(icon.get_width(), icon.get_height(), false, Image.FORMAT_RGBA8)
	var offsets := [Vector2i(0, 0), Vector2i(-5, 0), Vector2i(5, 0), Vector2i(0, -5), Vector2i(0, 5),
		Vector2i(-3, -3), Vector2i(-3, 3), Vector2i(3, -3), Vector2i(3, 3)]
	for y in range(6, icon.get_height() - 6):
		for x in range(6, icon.get_width() - 6):
			var alpha := 0.0
			for offset: Vector2i in offsets:
				alpha = maxf(alpha, icon.get_pixel(x + offset.x, y + offset.y).a)
			silhouette.set_pixel(x, y, Color(1.0, 1.0, 1.0, alpha))
	return silhouette
