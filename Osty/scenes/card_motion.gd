extends Node2D

const Score = preload("res://Osty/scenes/card_score.gd")
# FK angles in screen degrees. Each segment is relative to its parent.
# Index / middle / ring / little / thumb. Root and flame are animated separately.
const RareStage = preload("res://Osty/scenes/rare_stage.gd")
var stage
var rare = false
var extra = 0.0
const HAND = {
	"M":[61,62,39, 55,61,48, 49,63,51, 62,75, 87,-33,-30],
	"Q":[-30,69,70, 15,48,59, 35,42,41, 44,62, 82,-42,-36],
	"D":[-47,6,16, -16,55,51, -2,43,50, 32,58, 146,-9,-30],
	"L":[-34,37,53, -22,42,50, -7,46,46, 17,62, 134,-17,-35],
	"R":[20,11,47, 20,10,45, 18,12,43, 38,50, 127,6,-45],
	"B":[16,19,35, 12,16,43, 8,14,42, 26,49, 142,-8,-42],
	"C":[32,50,49, 26,51,51, 23,47,53, 47,65, 113,-9,-30],
	"F":[53,53,41, 50,51,43, 45,54,49, 60,64, 99,-23,-21],
	"H":[-26,63,61, -23,58,55, -16,52,52, -4,71, 116,-32,-21],
	"O":[-24,11,23, -13,12,18, -5,15,24, 16,54, 147,1,-46],
	"K":[-6,60,71, 17,61,57, 31,52,48, 48,60, 102,-36,-23],
	"P":[-11,2,5, 27,35,58, 31,40,58, 40,59, 116,0,-31],
	"S":[-46,16,22, -28,17,17, -9,19,20, 14,38, 151,-6,-42],
	"T":[24,24,34, -12,39,50, -7,38,45, 22,60, 119,2,-41],
	"V":[-29,5,11, -7,6,7, 29,43,50, 40,66, 128,-8,-34],
	"W":[-34,10,10, -13,12,10, 6,12,15, 36,60, 136,1,-39]
}
const COLORS = [Color("ffbd52"),Color("55dbff"),Color("5dffd0"),Color("ff713e"),Color("cd98ff"),Color("ff496f")]
const BONE_NAMES = ["index","index2","index3","middle","middle2","middle3","ring","ring2","ring3","pinky","pinky2","thumb","thumb2","thumb3"]
const PALM = Vector2(-15,-99)
var body: SpineSprite
var pivot
var flame
var joints = []
var iks = []
var save_rot = []
var save_mix = []
var saved = []
var ready_for_motion = false
var frames = []
var cues = []
var age = 0.0
var shade = Color.WHITE
var current = []
var here = PALM
var tip = Vector2.ZERO
var trail = []
var last_roll = 0.0
var blend = 0.0
var stretch = 1.0
var accent_points = {}


func _ready():
	process_priority = -20
	set_process(false)
	body = get_node_or_null("../Visuals")
	if not body or not body.get_skeleton(): return
	var sk = body.get_skeleton()
	pivot = sk.find_bone("root_adjust")
	flame = sk.find_bone("flame_base")
	if not pivot or not flame: return
	for key in BONE_NAMES:
		var b = sk.find_bone(key)
		if not b: return
		joints.append(b)
	iks = sk.get_ik_constraints()
	body.before_animation_state_apply.connect(_restore)
	body.before_world_transforms_change.connect(_apply)
	body.world_transforms_changed.connect(_after)
	ready_for_motion = true

func is_acting():
	return ready_for_motion and not frames.is_empty()

func play_card(key, target=Vector2.ZERO):
	if not ready_for_motion or not Score.TRACKS.has(key): return
	var score = Score.TRACKS[key]
	# Retain the current wrist and finger angles for a fast combo, not a hard reset.
	var start = [0,HAND.R,0,0,0,100,0.0]
	if is_acting() and not current.is_empty():
		start = current.duplicate()
		start[0] = 0
	frames = [start]
	for i in range(1,score[2].size()):
		var k = score[2][i]
		frames.append([k[0],HAND[k[1]],k[2],k[3],k[4],k[5],0.0 if i==score[2].size()-1 else 1.0])
	cues = score[1]
	shade = COLORS[score[0]]
	rare = cues.size()==1 and cues[0][0]==key.trim_prefix("Osty")
	extra = 0.0
	if stage:stage.stop()
	if rare:
		if not stage:
			stage=RareStage.new()
			add_child(stage)
			stage.setup(self)
		if target.x>0 and key in ["OstySicEm","OstyRightHand","OstyTitanPalm"]:
			extra=clampf((target.x-244.0)*0.72,-50.0,260.0)
			for j in range(1,frames.size()-1):
				var f=frames[j]
				var travel=smoothstep(15.0,137.0,f[2])
				f[2]+=extra*travel
		stage.start(cues[0][0],cues[0][1],shade,target)
	age = 0.0
	trail.clear()
	accent_points.clear()
	last_roll = start[4]
	current = start
	set_process(true)
	queue_redraw()

func _finish():
	if stage and rare:stage.stop()
	rare=false
	frames.clear()
	current = []
	trail.clear()
	set_process(false)
	queue_redraw()

func _process(delta):
	age += delta*30.0
	if age >= frames[-1][0]:
		_finish()
		return
	var i = 1
	while age > frames[i][0]: i+=1
	var a=frames[i-1]
	var b=frames[i]
	var u = (age-a[0])/float(b[0]-a[0])
	var t = u*u*(3.0-2.0*u)
	var fingers = []
	for j in 14:
		# Proximal phalanges lead the tips by a fraction of a frame.
		var s = clampf(u-0.10*(j%3)*u*(1-u)*3.0,0,1)
		fingers.append(lerpf(a[1][j],b[1][j],s*s*(3-2*s)))
	current = [age,fingers]
	for j in range(2,7): current.append(lerpf(a[j],b[j],t))
	blend = current[6]
	stretch = current[5]*0.01
	here = PALM + Vector2(current[2],current[3])
	if rare:stage.update_pose(age,here,blend)
	last_roll = lerpf(last_roll,current[4],1.0-exp(-delta*17.0))
	queue_redraw()

func _restore(_sprite):
	if saved.is_empty(): return
	pivot.set_x(saved[0])
	pivot.set_y(saved[1])
	pivot.set_rotation(saved[2])
	pivot.set_scale_x(saved[3])
	pivot.set_scale_y(saved[4])
	flame.set_rotation(saved[5])
	for i in joints.size(): joints[i].set_rotation(save_rot[i])
	for i in iks.size(): iks[i].set_mix(save_mix[i])
	saved.clear()

func _apply(_sprite):
	if not is_acting(): return
	var tr = body.get_animation_state().get_current(0)
	if tr and tr.get_animation() and tr.get_animation().get_name() in ["die","dead_loop","hurt","revive"]:
		_finish()
		return
	saved = [pivot.get_x(),pivot.get_y(),pivot.get_rotation(),pivot.get_scale_x(),pivot.get_scale_y(),flame.get_rotation()]
	var roll = current[4]
	var center = Vector2(4,-76)
	var offset = Vector2(current[2],current[3])+center-center.rotated(deg_to_rad(roll))*stretch
	pivot.set_x(saved[0]+offset.x/0.26)
	pivot.set_y(saved[1]-offset.y/0.26)
	pivot.set_rotation(saved[2]-roll)
	pivot.set_scale_x(saved[3]*stretch)
	pivot.set_scale_y(saved[4]*stretch)
	flame.set_rotation(saved[5]+(roll-last_roll)*0.68+roll*0.38)
	save_rot.clear()
	save_mix.clear()
	for i in joints.size():
		var joint=joints[i]
		save_rot.append(joint.get_rotation())
		joint.set_rotation(lerpf(save_rot[i],-current[1][i],blend))
	for ik in iks:
		save_mix.append(ik.get_mix())
		ik.set_mix(ik.get_mix()*(1.0-blend))

func _after(_sprite):
	if not is_acting(): return
	var b = joints[2]
	tip = body.transform * (Vector2(b.get_world_x(),b.get_world_y())+Vector2.RIGHT.rotated(deg_to_rad(b.get_world_rotation_x()))*b.get_data().get_length())
	if rare:
		stage.trace(tip,age)
		return
	trail.append([age,tip])
	while not trail.is_empty() and age-trail[0][0]>2.6: trail.pop_front()

func _draw():
	if not is_acting(): return
	if rare:return
	if trail.size()>=2:
		var h = trail[-1][1]
		var w = minf(1.0,h.distance_to(trail[0][1])/78.0)
		for i in range(1,trail.size()):
			var q = i/float(trail.size())
			draw_line(trail[i-1][1],trail[i][1],Color(shade,0.48*w*q*blend),q*8.0*w+0.6,true)
			draw_line(trail[i-1][1],trail[i][1],Color("e1fffd",0.72*w*q*blend),q*2.2+0.6,true)
	for cue in cues:
		var f = age-cue[1]
		if f>=-0.1 and f<12.0:
			_effect(cue[0],f,cue[1])


# Short, tapered marks keep silhouette and target labels readable.
func _flash(p,r,col,angle=0.0):
	if r<0.2:return
	var pts = PackedVector2Array()
	for i in 8:
		pts.append(p+Vector2.RIGHT.rotated(angle+i*PI/4.0)*r*([1,.17,.67,.17][i%4]))
	draw_circle(p,r*0.48,Color(col,col.a*0.20))
	draw_colored_polygon(pts,col)
	draw_circle(p,r*0.15,Color("fffbe8",col.a))

func _line(p,q,w,col):
	if p.distance_squared_to(q)<0.1:return
	var d = (q-p).normalized().orthogonal()*w
	draw_colored_polygon(PackedVector2Array([p,q+d,q+(q-p)*0.17,q-d]),col)

func _sweep(c,r,aspect,start,end,width,col,turn=0.0):
	var prev
	for n in 25:
		var u=n/24.0
		var a=lerpf(start,end,u)
		var pt=c+Vector2(cos(a)*r,sin(a)*r*aspect).rotated(turn)
		if n>0:
			var s=sin((u-0.02)*PI)*width
			draw_line(prev,pt,Color(col,col.a*0.21),s*2.4+0.8,true)
			draw_line(prev,pt,col,s+0.5,true)
			draw_line(prev,pt,Color("fffde3",col.a*0.88),s*0.27+0.2,true)
		prev=pt

func _card(p,angle,s,col,parchment=false):
	draw_set_transform(p,angle,Vector2(s,s))
	var r=Rect2(-13,-18,26,36)
	draw_rect(r.grow(2),Color("111425",col.a))
	draw_rect(r,Color("ebce96" if parchment else "1e2342",col.a))
	draw_rect(r,col,false,2,true)
	draw_rect(r.grow(-3),Color(col,col.a*0.67),false,1,true)
	if parchment:
		for i in 3:draw_line(Vector2(-7,-10+4*i),Vector2(7,-10+4*i),Color("724347",col.a),1.5)
		draw_circle(Vector2(3,8),5,Color("ae244b",col.a))
		_flash(Vector2(3,8),3,col)
	else:_flash(Vector2.ZERO,10,col,PI*0.5)
	draw_set_transform(Vector2.ZERO)

func _bone(p,angle,s,col):
	var d=Vector2.RIGHT.rotated(angle)*s
	var side=d.orthogonal()
	var a=p-11*d
	var b=p+11*d
	for i in 2:
		var ink=Color("242033" if i==0 else "fff2c4",col.a)
		draw_line(a,b,ink,(8-3*i)*s,true)
		for x in [a,b]:
			for j in [-1,1]:draw_circle(x+side*2.7*j,s*(5.4-i*1.7),ink)
	draw_line(a+side,b+side,col,s*1.8,true)

func _effect(tag,f,beat):
	var u=clampf(f/11.0,0,1)
	var e=1.0-(1.0-u)*(1.0-u)
	var opacity=smoothstep(-1.0,0.4,f)*(1-smoothstep(4.0,11.0,f))*minf(1.0,blend*2.8)
	if opacity<0.01:return
	var col=Color(shade,opacity)
	var hi=Color("fffade",opacity)
	var base=PALM
	for k in frames:
		if k[0]>=beat:
			base+=Vector2(k[2],k[3])
			break
	var floor_pt=Vector2(base.x+40,-9)
	var front=base+Vector2(76,34)
	match tag:
		"jab","tap","needle":
			var point_key=tag+str(beat)
			if not accent_points.has(point_key):accent_points[point_key]=tip
			var p=accent_points[point_key]
			if tag=="tap":p=Vector2(p.x,-8)
			if tag=="needle":
				_line(p-Vector2(85,0),p+Vector2(105*e,-11),5,col)
				_line(p,p+Vector2(111*e,-11),2,hi)
			else:_flash(p,(1-smoothstep(0,5,f))*39,col,0.25+u)
			if tag=="tap":_sweep(p,18+45*e,0.21,0,TAU,3,col)
			else:
				for i in 5:
					var v=Vector2.RIGHT.rotated((i-2)*0.52)
					_line(p+v*(22+60*e),p+v*(11+45*e),2.7,col)
		"wave","lure","guard","dome","shell","frost":
			if tag in ["wave","lure"]:
				for i in 2:
					var t=1-e if tag=="lure" else e
					_sweep(Vector2(50+t*97-i*25,-86),48+t*47,1.19,-1.19,1.03,6-i*2,col)
			elif tag in ["guard","dome"]:
				var radius=107+e*37
				var c=Vector2(0,-27)
				var a=-PI if tag=="dome" else -2.02
				_sweep(c,radius,1.12,a,0.12,8,col)
				_sweep(c,radius-11,1.12,a+0.43,-0.08,2,col)
				for i in 5:
					var angle=lerpf(a,-0.15,(i+0.3)/5.0)
					_flash(c+Vector2(cos(angle),sin(angle)*1.12)*radius,9+5*sin(i+u*5),hi)
			else:
				for i in 4:
					var p=here+Vector2(20+i*25,20+i*9)
					if tag=="frost":
						_line(p+Vector2(-6,12),p+Vector2(16,-30*e-15),6,col)
						_flash(p+Vector2(10,-20*e),10,hi)
					else:_sweep(p,30-i*2,1.2,-3.0,-0.15,6,col,0.32)
		"slash","rake","arc","cut","orbit","echo":
			var center=Vector2(base.x+40,-90)
			if tag=="echo":
				for i in 5:
					var dir=Vector2.RIGHT.rotated(-2.8+i*0.63+u*0.35)
					var v=dir.orthogonal()
					var p=here+dir*(65+e*58)
					draw_colored_polygon(PackedVector2Array([p-v*16-dir*3,p+v*16-dir*3,p+v*8-dir*23,p-v*8-dir*23]),Color(col,opacity*0.42))
					draw_line(p-v*10-dir*12,p-v*24+dir*2,col,5,true)
					for j in 4:
						var kn=p+v*(j-1.5)*8
						var q=kn+dir*(23-absf(j-1.3)*4)+v*(j-1.5)*4
						draw_line(kn,q,Color(col,opacity*0.70),5,true)
						_line(q+v*9+dir*12,q,3,hi)
					_sweep(p-dir*14,15,0.55,0,PI,5,col,dir.angle()+PI*0.5)
			elif tag=="orbit":
				_sweep(center,135,0.53,-3+u*5,1+u*5,6,col,-0.21)
				_bone(center+Vector2(cos(1+u*5)*135,sin(1+u*5)*72).rotated(-0.21),u*16,1.5,col)
			else:
				var count=3 if tag=="rake" else 2
				for i in count:
					var a=-2.75+e*1.65
					var rot=-0.62 if tag in ["cut","slash"] else 0.23
					_sweep(center+Vector2(i*6,i*15),98+e*22,0.74,a,a+2.73,9-i*2.7,col,rot)
		"slam","forge","burst","rise","gather","twain","rain":
			if tag in ["slam","forge"]:
				_sweep(floor_pt,34+128*e,0.16,-PI,PI,8*(1-u),col)
				for i in [-1,1]:
					for j in 4:
						var v=Vector2(i*(84+19*j),-15-9*j*j)
						_line(floor_pt+v*(0.25+e*0.84),floor_pt+v*e*0.62,6*(1-u),hi if j%2 else col)
			elif tag=="rain":
				for i in 9:
					var h=fmod(u*1.25+i*0.386,1.0)
					var p=Vector2(-110+i*41+h*55,-251+h*249)
					_line(p-Vector2(18,71),p,3,col)
					_bone(p,1.36,0.87,col)
			elif tag=="twain":
				for i in [-1,1]:
					_bone(here+Vector2(92*i*e,-38),i*(0.2+e*0.85),1.4,col)
					_flash(here+Vector2(108*i*e,-63),15,hi)
			else:
				for i in 11:
					var v=Vector2.RIGHT.rotated(i*2.4)
					var p=base+v*Vector2(103,69)*(e+0.48)
					if tag=="gather":p=here+v*Vector2(146,86)*(1-e)+Vector2(4,26)
					if tag=="rise":
						p=Vector2(-112+i*22,-15-e*(92+64*absf(v.x)))
						if i%2==0:
							_sweep(p+Vector2(0,20),8+e*11,0.43,-2.84,-0.3,2.8,col)
					if i%3==0 and tag!="rise":_bone(p,i+u*5,0.58+0.25*absf(v.y),col)
					else:
						var d=Vector2(1,-36) if tag=="rise" else v*25
						_line(p-d,p,3,col)
						_flash(p,7+3*v.y,hi)
		"fly","volley","recall","pair","fan","slip","hang","scroll","bone","darts":
			var count=5 if tag in ["fan","volley","darts"] else (2 if tag=="pair" else 1)
			for i in count:
				var p=front
				if tag=="darts":
					var phase=(f-i*1.42)/5.5
					if phase<0 or phase>1:continue
					var dir=Vector2.RIGHT.rotated(-0.26+(i-2)*0.24)
					var pt=front+dir*(30+phase*167)
					var pulse=Color(col,opacity*minf(1,(1-phase)*4))
					_line(pt-dir*80,pt,4,pulse)
					_bone(pt,dir.angle(),1.0,pulse)
					_flash(pt+dir*15,10,pulse)
					continue
				var ang=0.0
				var d=i-(count-1)*0.5
				var s=1.0
				match tag:
					"recall":
						p=Vector2(241,-163).lerp(here+Vector2(38,53),e)
						ang=1.6-e*2
					"pair","fan":
						ang=d*0.36
						p=Vector2(29,-39)+Vector2(d*(27+e*6),d*d*5-e*(110 if tag=="pair" else 21))
					"slip":
						p=Vector2(69+e*146,-96+u*u*92)
						ang=u*8
					"hang":
						p=here+Vector2(103,39+sin(u*PI)*10)
						ang=0.13*sin(u*5)
						s=1.29
					"scroll":
						p=Vector2(69,-35-6*sin(u*PI))
						ang=0.96-e*0.26
						s=1.54
					_:
						var v=Vector2.RIGHT.rotated(-0.18+d*0.255)
						p+=v*(11+e*141)
						ang=0.5+u*5
						_line(p-v*69,p,4,col)
				if tag in ["darts","bone"]:_bone(p,ang,s,col)
				else:_card(p,ang,s,col,tag=="scroll")
		"moon","clock","rune","seal","heart":
			var c=Vector2(88,-142) if tag!="seal" else Vector2(60,-37)
			var r=29+e*13
			if tag=="moon":
				c=Vector2(71,-168)
				r=57
			draw_circle(c,r,Color(col,opacity*0.14))
			_sweep(c,r,1,0,TAU,3.5,col)
			_sweep(c,r-6,1,-2+u*4,1.95+u*4,1.8,hi)
			if tag=="clock":
				draw_line(c,c+Vector2.UP.rotated(-u*4)*r*0.78,hi,3,true)
				draw_line(c,c+Vector2(-13,7),hi,3,true)
			elif tag=="heart":
				for side in [-1,1]:
					draw_circle(c+Vector2(side*9,-6),11,col)
					_line(c+Vector2(0,20),c+Vector2(7*side,-2),12,col)
			elif tag=="moon":_sweep(c,r-14,1,1,4.2,13,hi)
			else:
				for i in 5:
					var a=TAU*i/5.0+u
					draw_line(c+Vector2.RIGHT.rotated(a)*(r-7),c+Vector2.RIGHT.rotated(a+TAU*0.4)*(r-7),col,2,true)
				_flash(c,13,hi,u)
		"chain":
			for i in range(-6,7):
				var p=Vector2(34+19*i,-70-abs(i)*9+sin(i*0.62-u*5)*12)
				_sweep(p,12,0.58 if i%2 else 0.28,0,TAU,3.5,col,0.48 if i<0 else -0.48)
		"ember","cocoon","grip","volt":
			var c=here+Vector2(34,49)
			if tag=="volt":
				for i in 4:
					var p=c
					for j in 4:
						var q=p+Vector2.RIGHT.rotated(i*1.71+0.5+0.56*sin(j*4+f*2))*24
						draw_line(p,q,col,4,true)
						draw_line(p,q,hi,1.4,true)
						p=q
			elif tag=="grip":
				for i in 7:
					var v=Vector2.RIGHT.rotated(i*TAU/7)
					_line(c+v*(87-44*e),c+v*(60-44*e),4,hi)
			else:
				for i in 3:
					var r=25+i*7+sin(5*u)*4
					_sweep(c,r,0.57,u*6+i,u*6+i+4.8,5,col,-0.5+i*1.24)
				if tag=="cocoon":_card(c,-0.24,0.8,hi)
				else:_flash(c,18+6*sin(u*9),hi,u)

