extends SceneTree
## 只读探针：把真实场景按指定窗口尺寸渲染出来并存 PNG，用于「肉眼 + 像素」对比。
## 用法：
##   Godot ... --script tools/probes/scene_shot.gd -- <场景res> <宽> <高> <输出png> [相机位置x,y,z] [注视点x,y,z]
##   例：... -- <场景> 1280 720 out.png 2.5,3.5,-3.5 0,1.1,-8.6

var _scene: Node


func _initialize() -> void:
	var a := OS.get_cmdline_user_args()
	var path := a[0] if a.size() > 0 else "res://scenes/debug/DungeonMap2D.tscn"
	var w := int(a[1]) if a.size() > 1 else 1280
	var h := int(a[2]) if a.size() > 2 else 720
	var out := a[3] if a.size() > 3 else "user://shot.png"
	var cam_pos := a[4] if a.size() > 4 else ""
	var cam_look := a[5] if a.size() > 5 else ""
	DisplayServer.window_set_size(Vector2i(w, h))
	_scene = load(path).instantiate()
	root.add_child(_scene)
	_go(out, w, h, cam_pos, cam_look)


func _parse_vec3(s: String) -> Vector3:
	var p := s.split(",")
	return Vector3(float(p[0]), float(p[1]), float(p[2]))


func _go(out: String, w: int, h: int, cam_pos: String, cam_look: String) -> void:
	# 等几帧让布局/容器/绘制稳定
	for i in 12:
		await process_frame
	await process_frame
	# 相机覆写必须在场景 _Ready 之后（C# _Ready 会重设 MainCamera）
	if cam_pos != "" or cam_look != "":
		var cam := _scene.get_node_or_null("MainCamera") as Camera3D
		if cam != null:
			if cam_pos != "":
				cam.global_position = _parse_vec3(cam_pos)
			if cam_look != "":
				cam.look_at(_parse_vec3(cam_look), Vector3.UP)
			for i in 3:
				await process_frame
	var img := root.get_viewport().get_texture().get_image()
	var err := img.save_png(out)
	var vp := root.get_visible_rect().size
	print("[shot] %dx%d viewport=%s -> %s (err=%d)" % [w, h, vp, out, err])
	quit(0)
