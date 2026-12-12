extends Node2D
# Two planes share one score. All coordinates are relative to the battle visual.
const WHITE=Color("fffae3")
const ICE=Color("7ce9ff")
const GOLD=Color("ffca60")
const MINT=Color("58ffd2")
const INK=Color("111028")
const RED=Color("ff3a67")
var host
var underlay
var original_color=Color.WHITE
var rear
var glowmap
var paint
var ghosts=[]
var path=[]
var hands=[]
var active=false
var action_id=""
var beat=0
var tint=ICE
var time=0.0
var loc=Vector2.ZERO
var target=Vector2.ZERO
var level=0.0
var used=0
var anchor=Vector2.ZERO
var lockpoint={}
var tether=Vector2.ZERO

func setup(h):
	host=h
	underlay=Node2D.new()
	underlay.show_behind_parent=true
	host.body.add_child(underlay)
	host.body.move_child(underlay,0)
	underlay.transform=host.body.transform.affine_inverse()
	rear=Node2D.new()
	underlay.add_child(rear)
	rear.draw.connect(_behind)
	var grad=Gradient.new()
	grad.offsets=PackedFloat32Array([0.0,0.14,0.40,0.73,1.0])
	grad.colors=PackedColorArray([Color.WHITE,Color(1,1,1,0.71),Color(1,1,1,0.25),Color(1,1,1,0.046),Color.TRANSPARENT])
	glowmap=GradientTexture2D.new()
	glowmap.width=192
	glowmap.height=192
	glowmap.fill=GradientTexture2D.FILL_RADIAL
	glowmap.fill_from=Vector2(0.5,0.5)
	glowmap.fill_to=Vector2(1,0.5)
	glowmap.gradient=grad
	for j in [2,5,8,10,13]:hands.append(h.joints[j])

func start(k,b,c,t):
	active=true
	underlay.visible=true
	original_color=host.body.modulate
	action_id=k
	beat=b
	tint=c
	time=0.0
	target=t
	anchor=Vector2.ZERO
	lockpoint.clear()
	level=0
	visible=true
	tether=t if t!=Vector2.ZERO else Vector2(307,-107)
	if k=="SharedMarrow":
		tether.x=clampf(tether.x,-680,680)
		tether.y=clampf(tether.y,-180,-45)
	else:
		tether.x=clampf(tether.x,181,880)
		tether.y=clampf(tether.y,-254,-50)

func stop():
	if active and action_id=="CollapseReboot":host.body.modulate=original_color
	underlay.visible=false
	active=false
	path.clear()
	for g in ghosts:
		g[0].visible=false
		g[0].process_mode=Node.PROCESS_MODE_DISABLED
	visible=false

func trace(_tip,age):
	var fingers=[]
	for b in hands:
		var v=Vector2.RIGHT.rotated(deg_to_rad(b.get_world_rotation_x()))*b.get_data().get_length()
		fingers.append(host.body.transform*(Vector2(b.get_world_x(),b.get_world_y())+v))
	path.append([age,fingers])
	while path.size()>1 and age-path[0][0]>3.8:path.pop_front()
	if age>=beat and anchor==Vector2.ZERO:anchor=fingers[0]

# Reuse articulated silhouettes. Echo hands have their own finger pose, never an image copy.
func _echo(p,angle,size,pose,c,opacity):
	if opacity<0.02 or used>=8:return
	if ghosts.size()<=used:
		var sp=SpineSprite.new()
		sp.set_skeleton_data_res(host.body.get_skeleton_data_res())
		underlay.add_child(sp)
		var sk=sp.get_skeleton()
		var bones=[]
		for key in host.BONE_NAMES:bones.append(sk.find_bone(key))
		var obj=[sp,bones,sk.get_ik_constraints(),host.HAND.R]
		sp.before_world_transforms_change.connect(func(_s):
			for ik in obj[2]:ik.set_mix(0.0)
			for j in 14:obj[1][j].set_rotation(-obj[3][j])
		)
		sp.get_animation_state().set_animation("idle_loop",true,0)
		ghosts.append(obj)
	var g=ghosts[used]
	used+=1
	var sp=g[0]
	g[3]=host.HAND[pose]
	sp.process_mode=Node.PROCESS_MODE_INHERIT
	sp.visible=true
	sp.rotation=angle
	sp.scale=Vector2.ONE*0.26*size
	sp.position=p-Vector2(4,-76).rotated(angle)*size
	sp.modulate=Color(c,clampf(opacity,0,1))
	
func update_pose(t,h,b):
	time=t
	loc=h
	level=minf(1,b*1.65)*smoothstep(0,3.5,time)
	used=0
	var a=time-beat
	var pulse=_win(time,3,beat+11,5)
	var r=host.current[4]*PI/180
	if action_id=="ThousandHandsFake":
		for i in 8:
			var j=i/2
			var side=-1 if i%2==0 else 1
			var k=smoothstep(3+j*1.4,12+j*1.5,time)*(1-smoothstep(22+j,29+j,time))
			var phi=-PI/2+side*(0.26+j*0.36+0.16*sin(time*0.31))
			var center=Vector2(0,-86)+Vector2.RIGHT.rotated(phi)*k*(104+9*j)
			_echo(center,phi+0.13,0.45+0.32*k,"O" if j%2 else "S",ICE.lerp(MINT,j*0.19),k*0.85)
	elif action_id in ["ColossusForm","UnbrokenFrame","TombColossus"]:
		for side in [-1,1]:
			var ang=side*(0.35+0.26*pulse)
			var p=Vector2(side*(63+79*pulse),-104-34*pulse)
			if action_id=="TombColossus":p+=Vector2(52,-78*(1-smoothstep(11,16,t)))
			_echo(p,-1.56+ang,0.66+0.42*pulse,"F" if action_id=="TombColossus" else "O",tint,pulse*0.57)
	elif action_id=="ShackleDebt" or action_id=="CreditReplica":
		_echo(Vector2(-73-57*pulse,-135-56*pulse),-0.61,0.87,"V" if action_id=="CreditReplica" else "P",Color("c8a3ff"),0.63*pulse)
	elif action_id=="SharedMarrow":
		_echo(tether+Vector2(-13,0),-0.31,0.60,"H",MINT,0.65*_win(t,8,27,5))
	elif action_id in ["SicEm","RightHand","TitanPalm","ThrowWholeArm","PowerPitch","Snap","FiveFingerBarrage","DebtShiftAura","BoneStorm","MarrowFrenzy"]:
		for j in 3:
			var prev=maxf(0.01,time-(j+1)*1.52)
			var k=1
			while prev>host.frames[k][0]:k+=1
			var aa=host.frames[k-1]
			var bb=host.frames[k]
			var f=smoothstep(aa[0],bb[0],prev)
			var pos=Vector2(lerpf(aa[2],bb[2],f),lerpf(aa[3],bb[3],f))+host.PALM
			var amount=clampf(pos.distance_to(loc)/90.0,0,1)
			_echo(pos,lerpf(aa[4],bb[4],f)*PI/180,lerpf(aa[5],bb[5],f)*0.01,"F" if action_id=="RightHand" else "O",tint,level*amount*(0.39-j*0.09))
	for j in range(used,ghosts.size()):
		ghosts[j][0].visible=false
		ghosts[j][0].process_mode=Node.PROCESS_MODE_DISABLED
	if action_id=="CollapseReboot":
		var vanish=_win(t,7,18,3)
		host.body.modulate=original_color*Color(1,1,1,1-0.94*vanish)
	rear.queue_redraw()
	queue_redraw()

func _win(t,a,b,x=3.0):
	return smoothstep(a,a+x,t)*(1.0-smoothstep(b-x,b,t))
func _dir(a):return Vector2(cos(a),sin(a))
func _col(c,a):return Color(c,clampf(a*level*c.a,0,1))
func glow(p,r,c,a,aspect=1.0):
	if a<0.01 or r<1:return
	var d=Vector2(r,r*aspect)
	paint.draw_texture_rect(glowmap,Rect2(p-d,d*2),false,_col(c,a))
func ray(p,q,w,c,a):
	if a<=0.01 or w<0.05 or p.distance_squared_to(q)<0.1:return
	var v=(q-p).orthogonal().normalized()*w
	var m=p.lerp(q,0.31)
	paint.draw_colored_polygon(PackedVector2Array([p,m+v,q,m-v]),_col(c,a))
func star(p,r,c,a,rot=0.0):
	if r<1 or a<0.02:return
	glow(p,r*1.42,c,0.63*a)
	for i in 4:
		var v=_dir(rot+i*PI/2)
		ray(p-v*r*0.17,p+v*r*(1.0 if i%2==0 else 0.67),r*0.11,c,a)
		ray(p-v*r*0.14,p+v*r*(0.7 if i%2==0 else 0.45),r*0.044,WHITE,a)
	paint.draw_circle(p,r*0.10,_col(WHITE,a))
func strip(pts,w,c,a):
	if pts.size()<2 or a<=0.01 or w<0.15:return
	# Layer a tapered outer wash, a pigment edge and a narrow hot center.
	for layer in 3:
		var factor=[1.85,0.84,0.24][layer]
		var color=_col(WHITE if layer==2 else c,a*[0.17,0.83,0.95][layer])
		var xy=PackedVector2Array()
		var triangles=PackedInt32Array()
		var colors=PackedColorArray([color])
		for j in pts.size():
			var d=pts[mini(pts.size()-1,j+1)]-pts[maxi(0,j-1)]
			var f=float(j)/(pts.size()-1)
			var v=d.normalized().orthogonal()*w*factor*pow(maxf(0,sin(f*PI)),0.83)*(.4+.75*f)
			xy.push_back(pts[j]+v)
			xy.push_back(pts[j]-v)
			if j>0:
				var u=j*2
				triangles.append_array(PackedInt32Array([u-2,u-1,u,u,u-1,u+1]))
		RenderingServer.canvas_item_add_triangle_array(paint.get_canvas_item(),triangles,xy,colors)
func arc2(p,rx,ry,theta,start,end,w,c,a):
	if a<0.01 or absf(end-start)<0.03:return
	var pts=[]
	var count=clampi(int(absf(end-start)*6),9,38)
	for j in count+1:
		pts.append(p+(_dir(lerpf(start,end,j/float(count)))*Vector2(rx,ry)).rotated(theta))
	strip(pts,w,c,a)
func stroke(p,q,bend,w,c,a):
	var pts=[]
	for j in 13:
		var f=j/12.0
		pts.append(p.lerp(q,f)+bend*(4*f*(1.0-f)))
	strip(pts,w,c,a)
func blast(p,k,c,r,angle=-1.57,spread=3.1):
	if k<0 or k>=12:return
	var t=k/12.0
	var e=1-pow(1-t,3)
	var a=(1-t)*(1-t)
	star(p,(1-t)*r*0.63,c,a,-0.22)
	for i in 26:
		var v=_dir(angle+spread*(fmod(i*0.618,1)-0.5))
		var len2=r*(0.37+0.74*fmod(i*0.383+0.34,1.0))
		var q=p+v*(len2*(0.13+e))+Vector2.DOWN*32*t*t
		var ink=c if i%3 else WHITE
		ray(q-v*(1-t)*len2*0.5,q,1.5+(i%4)*0.82,ink,1.0-t)
		if i%4==0:star(q,7,ink,a,angle)
func rumble(p,k,c,r):
	if k<0 or k>=16:return
	var t=k/16
	var e=1-pow(1-t,3)
	var a=1-smoothstep(0.17,1,t)
	glow(p,r,c,a*0.7,0.19)
	for i in 2:arc2(p,18+r*e*(1.0-i*0.21),4+24*e,0,PI*t+i*2,TAU+PI*t+i*2,5-i*2,c,a)
	for i in 13:
		var side=1 if i%2 else -1
		var v=Vector2(side*(r*0.36+fmod(0.67*i,1)*r*0.62),-23-fmod(0.33*i,1)*146)
		var q=p+v*Vector2(e,sin(PI*t))
		var dx=Vector2(6+i%6,0).rotated(i+t*side*4)
		var dy=dx.orthogonal()*0.69
		paint.draw_colored_polygon(PackedVector2Array([q-dx,q-dy,q+dx,q+dy*1.6]),_col(INK,a))
		paint.draw_colored_polygon(PackedVector2Array([q-dx,q-dy,q+dx]),_col(c,a))
		if i%2==0:ray(q,q-v*0.39,2,c,a)
	blast(p,k,c,r*0.88)
func halo(p,r,k,c,a,n=8):
	if a<=0.01:return
	glow(p,r*1.4,c,0.25*a)
	for j in 2:
		var th=k*(1 if j==0 else -1)
		arc2(p,r-j*9,r-j*9,0,th,th+5.97,3.8-j*1.7,c,a)
	for i in n:
		var u=_dir(i*TAU/n+k)
		var side=u.orthogonal()
		var q=p+u*r
		var l=15 if i%2==0 else 7
		ray(q-u*6,q+u*l,3.3,WHITE,a)
		paint.draw_line(q-u*4+side*5,q+u*5,c if a>0.95 else _col(c,a),1.7,true)
func shard(p,ang,s,c,a):
	if a<0.04:return
	var v=_dir(ang)*s
	var d=v.orthogonal()
	var q=p+v*22
	var b=p-v*17
	var poly=PackedVector2Array([q,b+d*6,b-v*8,b-d*7])
	paint.draw_colored_polygon(poly,_col(INK,a))
	paint.draw_colored_polygon(PackedVector2Array([q-v*3,b+d*4,b-v*5,b-d*5]),_col(WHITE,a))
	paint.draw_colored_polygon(PackedVector2Array([q-v*3,b-v*5,b-d*5]),_col(c,a))
func _behind():
	if not active:return
	paint=rear
	var u=_win(time,1,host.frames[-1][0]-1,5)
	glow(Vector2(16,-112),348,Color("040519"),0.94*u,0.83)
	glow(loc,162,tint,0.54*u,0.88)
	glow(Vector2(loc.x,-16),151,tint,u*0.5,0.19)
	draw_score(false)
func _draw():
	if not active:return
	paint=self
	if path.size()>2:
		for j in [0,1,2,4]:
			var pts=[]
			for sample in path:pts.append(sample[1][j])
			if pts[0].distance_to(pts[-1])>35:strip(pts,4 if j else 7,tint,0.55 if j else 0.85)
	draw_score(true)



func card(p,roll,size,c,a,paper=false):
	if a<=0.03:return
	paint.draw_set_transform(p,roll,Vector2.ONE*size)
	var rect=Rect2(-18,-25,36,50)
	paint.draw_rect(rect.grow(2),_col(INK,a))
	paint.draw_rect(rect,_col(Color("f6d6a4") if paper else Color("151432"),a))
	paint.draw_rect(rect,_col(c,a),false,2.3,true)
	paint.draw_rect(rect.grow(-4),_col(c,a*0.64),false,1,true)
	if paper:
		for i in 4:paint.draw_line(Vector2(-10,-14+5*i),Vector2(10-i,-14+5*i),_col(INK,a*0.74),1.8,true)
		paint.draw_circle(Vector2(3,12),7,_col(Color("9a1543"),a))
		star(Vector2(3,12),5,GOLD,a)
	else:
		for side in [1,-1]:
			paint.draw_polyline(PackedVector2Array([Vector2(0,-15),Vector2(9*side,0),Vector2(0,15)]),_col(c,a),1.4,true)
		star(Vector2.ZERO,9,c,a,PI/2)
	paint.draw_set_transform(Vector2.ZERO)

func chain(p,q,bend,c,a):
	if a<0.02:return
	var sep=q-p
	var count=clampi(int(sep.length()/18.0),6,37)
	for i in count:
		var f=(0.5+i)/count
		var v=p.lerp(q,f)+bend*4.0*f*(1.0-f)
		var d=sep+bend*4.0*(1-2*f)
		var radius=d.length()/count*0.65
		var pts=PackedVector2Array()
		for j in 13:pts.append(v+(_dir(j*TAU/12)*Vector2(radius,5.4 if i%2 else 2.6)).rotated(d.angle()))
		paint.draw_polyline(pts,_col(INK,a),5.5,true)
		paint.draw_polyline(pts,_col(c,a),2.9,true)
		paint.draw_line(pts[7],pts[10],_col(WHITE,a),1.45,true)
func ribs(cen,r,t,c,a,front):
	for side in [-1,1]:
		for j in 5:
			var grow=smoothstep(2+j*1.45,9+j*1.45,t)
			if grow<0.04:continue
			var p=cen+Vector2(side*16,-r*0.94+j*0.29*r)
			var q=p+Vector2(side*r*(0.72+0.28*sin(j*.8)),0.3*r)*grow
			var end=q+Vector2(-side*r*0.33,r*0.32)*grow
			if not front:
				stroke(p,q,Vector2(side*16,-0.22*r),13,Color("e7e2b7"),a)
				star(q,10,c,a)
			else:
				stroke(q,end,Vector2(side*r*0.10,r*0.04),9,c,a)
func spire(p,h,w,angle,c,a):
	if h<2 or a<0.01:return
	var v=Vector2.UP.rotated(angle)
	var d=Vector2.RIGHT.rotated(angle)*w
	var q=p+v*h
	var r=p+v*h*0.63+d*0.36
	paint.draw_colored_polygon(PackedVector2Array([p-d,p-d*0.66+v*h*0.66,q,p+d*0.8+v*h*0.79,p+d]),_col(INK,a))
	paint.draw_colored_polygon(PackedVector2Array([p-d*0.88,q,r,p+d*.63]),_col(c,a*0.79))
	paint.draw_colored_polygon(PackedVector2Array([p-d*.48,q,r]),_col(WHITE,a*0.89))
	ray(p,q,2.8,WHITE,a)
func draw_score(front):
	var t=time
	var f=t-beat
	var c=tint
	var a=_win(t,1,host.frames[-1][0]-2,5)
	var release=smoothstep(beat-2,beat+3,t)
	var p=Vector2(0,-111)
	var z=Vector2(0,-8)
	var rot=t*.15
	var flick=1-smoothstep(1,10,f)
	var crest=_win(f,-1,14,3)
	var center=loc+Vector2(39,31)
	if not front:
		# Specks bend around the wrist and accelerate out of the silhouette.
		for i in 19:
			var phi=i*2.4+rot*0.26
			var v=_dir(phi)
			var dist=68+fmod(27.29*i+2*t,86)+release*(38+2*i)
			var q=loc+v*Vector2(dist,dist*.73)
			if q.y>3 or q.y< -306 or abs(q.x)>211:continue
			ray(q-v.orthogonal()*11,q,1.9,c,a*0.77)
			if i%4==0:star(q,7,c,a*0.8,phi)
	match action_id:
		"Snap":
			if not front:
				var g=1-smoothstep(8,11,t)
				for i in 9:
					var v=_dir(TAU*i/9+rot)
					ray(center+v*117,center,4,c,g)
				halo(center,91-58*smoothstep(1,8,t),rot,c,g,6)
			elif f>=0:
				var q=anchor if anchor!=Vector2.ZERO else host.tip
				var hit=q.lerp(tether,smoothstep(0,2,f))
				stroke(q-Vector2(88,2),hit+Vector2(86,-6),Vector2(1,-3),17,c,flick)
				for j in 3:
					arc2(q.lerp(hit,.65),21+f*4,53+f*7,-0.37,0,TAU,7-j,c,_win(f-j*1.8,-1,10,2))
					q.x-=39
				blast(tether,f-1,c,145,0,5.3)
		"SicEm":
			for i in 3:
				var k=t-[7,14,22][i]
				if k<0 or k>10:continue
				var x=Vector2(127+30*i+host.extra,-104)
				var w=1-smoothstep(2,10,k)
				if front:
					for j in 3:
						var ang=0.73 if i%2==0 else -0.69
						arc2(x+Vector2(3,j*16-9),116+3*i,68,ang,-2.7+k*.16,-0.4+k*.16,9-j,c,w)
					blast(x+Vector2(78,2),k,GOLD if i==2 else c,101+i*20,-0.15,3.4)
				else:glow(x,163,c,w*.79)
		"RightHand":
			var x=Vector2(153+host.extra,-45)
			if front:
				rumble(x+Vector2(0,39),f-1,GOLD,166)
				if f>=1:
					blast(x,f-1,Color("ff7626"),139,-1.3,4.2)
					star(x,104,GOLD,flick,-0.23)
			else:
				for j in 4:
					var y=p+Vector2(10,-86+j*32)
					stroke(y-Vector2(104,0),x+Vector2(62,j*6),Vector2(4,-43),12-j*2,Color("ff691f"),_win(t,4+j,18,3))
				halo(x,76+12*sin(rot),-rot,GOLD,_win(t,5,22,5),10)
		"TitanPalm":
			var x=Vector2(183+host.extra,-13)
			if not front:
				for i in 12:
					var q=x+Vector2(-150+i*26,-3)
					if f<1:ray(q+Vector2(-120,-305-i%4*27),q,4+i%4,c,_win(t,6,14,2))
					else:spire(q,(70+fmod(133*i,106))*_win(f-i%3,0,14,3),16+i%6,(i-5.5)*.14,c,1-smoothstep(5,14,f))
				glow(x,278,Color("ff6229"),crest)
			else:
				rumble(x,f,c,212)
				if f>0:
					for side in [-1,1]:
						stroke(x,x+Vector2(side*(141+f*6),-182),Vector2(side*32,31),15,GOLD,flick)
		"BoneStorm":
			if not front:
				for j in 3:
					arc2(Vector2(117,-274+j*19),197-j*26,29,-.13,rot+j,rot+j+5.8,9-j,c,a)
			for i in 26:
				if (i%3==0)!=front:continue
				var k=t-5-fmod(i*5.36,19.5)
				if k<0 or k>12:continue
				var q=Vector2(-31+fmod(i*127.5,431),-9-i%3*10)
				var v=Vector2(78,239)
				var h=clampf(k/7,0,1)
				var head=q-(1-h*h)*v
				if k<7:
					ray(head-v*.29,head,6,c,1)
					shard(head,v.angle(),.74+(i%4)*.22,c,1)
				else:
					star(q,32,c,1-smoothstep(7,12,k),0.26)
					arc2(q,12*(k-6),3*(k-6),0,0,TAU,2,c,1-smoothstep(7,12,k))
		"CollapseReboot":
			var g=_win(t,5,22,4)
			if front:
				for i in 15:
					var h=sin(clampf((t-6)/15,0,1)*PI)
					var q=Vector2(0,-54)+_dir(i*2.4+rot)*Vector2(147,94)*h+Vector2(0,-h*61)
					splint(q,rot*1.6+i,0.88+0.33*sin(i),c,g)
				glow(p,122,c,g)
				star(p,68,c,g,rot)
				blast(p,t-18,c,146,-1.57,5.9)
			else:
				rumble(z,t-8,c,125)
		"AbsoluteGuard","OssifyExcess":
			var convert=action_id=="OssifyExcess"
			var s=1.0-release*.72 if convert else .78+.22*release
			var q=Vector2(0,-31-48*(1-s))
			var shield=a*(1-release if convert else 1.0)
			if not front:
				glow(q,188*s,c,shield*.8)
				if convert:ribs(p,108,t-9,c,release*a,false)
			else:
				for j in 3:
					arc2(q,(171-10*j)*s,(181-10*j)*s,0,-PI+.06+j*.21,-0.05-j*.21,7-j*2,c,shield)
				for i in 9:
					var h=PI*(i+0.5)/9+PI
					var pt=q+_dir(h)*s*163
					shard(pt,h+PI/2,.95,c,shield)
					star(pt,15,c,shield,h)
				if convert:
					ribs(p,108,t-9,c,release*a,true)
					for j in 4:shard(loc+Vector2(16+17*j,-17+6*j),-1.17,1.02,c,release*a)
				else:
					for i in 3:
						var pt=q+_dir(-1.46+i*.54)*167
						blast(pt,f-3*i,c,80,-1.46+i*.54,PI)
		"ColossusForm","UnbrokenFrame","TombColossus":
			var grave=action_id=="TombColossus"
			var tall=action_id=="ColossusForm"
			if not front:
				if grave:
					for i in 7:
						var pt=Vector2(-166+61*i,-6)
						spire(pt,(135+fmod(i*151,136))*_win(t,5+abs(i-3),31,6),25,(i-3)*.12,c,a)
				else:
					halo(Vector2(0,-157),138,rot*0.24,c,a,12)
					if tall:ribs(Vector2(0,-132),149,t,c,a,false)
					if not tall:
						arc2(Vector2(0,-195),105,105,0,0.3,3.98,26,c,a)
			else:
				if tall:ribs(Vector2(0,-132),149,t,c,a,true)
				if tall or grave:rumble(Vector2(112 if grave else 12,-10),f,c,179)
				else:
					for j in 7:
						var v=_dir(PI+(j+1)*PI/8)
						shard(p+v*(87+release*82),v.angle(),1.0,c,a)
						star(p+v*(105+release*82),13,WHITE,crest)
		"FiveFingerBarrage","ThrowWholeArm","ShackleDebt","PowerPitch":
			var darts=action_id=="FiveFingerBarrage"
			var echo=action_id=="ShackleDebt"
			var wind=action_id=="PowerPitch"
			var count=5 if darts else (2 if echo else (1 if wind else 9))
			if not front:
				for j in 3:
					if darts:
						arc2(Vector2(30,-109),88-j*12,103-j*11,.18,rot+j*2,rot+j*2+3.7,6-j,c,a)
					elif echo:
						arc2(Vector2(73-j*30,-101-j*25),67,44,.55,rot+j*2,rot+j*2+4.1,5-j,c,a)
					elif wind:
						for side in [-1,1]:
							stroke(loc,Vector2(193,-98+side*(82+27*j)),Vector2(0,side*(75-23*j)),7-j,c,a*(1-smoothstep(17,22,t)))
					else:
						arc2(loc,133-j*17,45+j*7,-0.27,rot+j*2,rot+j*2+4.2,9-j*2,c,a)
				if wind:
					halo(Vector2(-62,-119),104-52*release,rot,c,a)
					glow(loc,150,GOLD,crest*.63)
			else:
				for i in count:
					var k=t-(9+i*4 if darts else (8+i*10 if echo else (19 if wind else 10+i*0.62)))
					if k<0 or k>=10:continue
					var h=k/10
					var ang=-.17+(i-(count-1)*.5)*(.25 if darts else .133)
					var v=_dir(ang)
					var start=Vector2(83,-98) if not echo else Vector2(88-i*29,-82-i*79)
					if darts and not path.is_empty():
						if not lockpoint.has(i):lockpoint[i]=path[-1][1][i if i!=4 else 0]
						start=lockpoint[i]
					var q=start+v*(25+h*(268 if darts else 303))
					var op=1-smoothstep(6,10,k)
					stroke(start-v*15,q,Vector2(0,-14*sin(i)),8 if not wind else 19,c,op)
					star(q,26,c,op,ang)
					if darts:shard(q,ang,1.27,c,op)
					else:card(q,ang+rot+i,1.26 if not wind else 1.9,c,op)
				if wind:blast(Vector2(118,-119),t-19,GOLD,148,-.09,2.9)
		"ThousandHandsFake":
			if not front:
				halo(Vector2(0,-132),173,rot*.29,ICE,a,18)
				for j in 8:
					var v=_dir(PI+(j+.5)*PI/8)
					var q=p+v*(163+24*release)
					star(q,20,WHITE,a,rot)
					ray(p+v*104,q,4,ICE,a)
			else:
				for i in 3:
					var x=rot*1.3+i*2.1
					arc2(Vector2(0,-75+i*6),207,55,0.11*sin(rot),x,x+1.93,5.5,c,a)
					shard(Vector2(0,-75+i*6)+_dir(x+1.93)*Vector2(207,55),x+2.9,.87,c,a)
		"IronGrip","DebtShiftAura":
			var curse=action_id=="DebtShiftAura"
			var capture=_win(t,2,24 if curse else 29,5)
			if not front:
				for j in [-1,1]:
					var q=Vector2(j*229,-152-67*j)
					chain(q,center,Vector2(-21,82-76*release),c,capture*(1-release if curse else 1))
					halo(q,39,rot*j,c,capture,5)
			else:
				if curse:
					for i in 3:
						var h=smoothstep(11+i,24+i,t)
						var q=Vector2(36,-82).lerp(Vector2(350,-113+(i-1)*98),h)
						var op=_win(t,6,30,5)
						chain(Vector2(8,-83),q,Vector2(6,-34+19*i),c,op*release)
						card(q,rot+i*0.72,0.92,c,op,true)
						star(q,35,c,op*release)
					blast(Vector2(118,-112),f,c,135,0,2.8)
				else:
					var core=Vector2(4,-45)
					for j in [-1,1]:
						chain(core+Vector2(-118,43*j),core+Vector2(118,-43*j),Vector2(6,35-38*release),c,capture)
					halo(core,54-25*release,rot,c,capture,6)
					star(core,54,GOLD,crest)
					blast(core,f,c,95,0,6.28)
		"BankruptcyReset":
			if not front:
				halo(p,142,rot,RED.lerp(c,release),a,11)
				rumble(z,f+1,c,158)
			else:
				for i in 6:
					var v=_dir(i*TAU/6-rot)
					var q=p+v*Vector2(157,106)*(1-smoothstep(6,13,t))
					card(q,i-rot,1.03,RED,a*(1-smoothstep(9,13,t)),true)
					var g=clampf((t-12)/15,0,1)
					var pos=p+Vector2((i-2.5)*63,-147+abs(i-2.5)*41)*g
					stroke(p,pos,Vector2(28*g,-39*g),4,c,crest*g)
					if g>0.04:card(pos,(i-2.5)*0.31,g*1.21,c,a)
				blast(p,f,c,149,-1.55,6.0)
		"BoneCreditor":
			if not front:
				halo(Vector2(0,-144),157,-rot*.34,GOLD,a,12)
				for j in [-1,1]:
					chain(Vector2(0,-253),Vector2(192*j,-106),Vector2(24*j,60),c,a)
					card(Vector2(192*j,-86),sin(rot)*.22,1.07,c,a,true)
			else:
				var h=_win(t,5,28,5)
				for i in 5:
					var q=Vector2((i-2)*33,-226+10*abs(i-2))
					var v=_dir(-PI/2+(i-2)*0.27)
					shard(q,v.angle(),h*(1.34 if i==2 else 1.04),c,h)
					star(q+v*28,14,WHITE,h)
				arc2(Vector2(0,-256),88,59,0,0.4,2.72,7,GOLD,h)
				for j in [-1,1]:
					var q=Vector2(77*j,-38)
					halo(q,31,rot*j,GOLD,h,5)
					star(q,17,GOLD,h)
				rumble(Vector2(58,-5),t-27,c,94)
		"QuickReload","CreditReplica","CoveringBarrage":
			var clone=action_id=="CreditReplica"
			var seal=action_id=="CoveringBarrage"
			var core=Vector2(48,-80) if seal else Vector2(106,-140)
			if clone:core=Vector2(25,-91)
			if not front:
				glow(core,139,c,a*0.93)
				if not seal:
					halo(core,98 if clone else 75,rot*0.7,c,a,7)
				if not clone and not seal:
					for j in 4:
						var x=Vector2(-97+64*j,-26)
						stroke(x,core,Vector2(22*(j-2),-63),4,c,a)
			else:
				if seal:
					card(core,-.28,1.35,c,a)
					for j in 6:
						var start=j*0.61-rot*1.3
						arc2(core,62+j*3,21+4*j,j*.47,start,start+4.9,5,GOLD,_win(t,3+j,30,6))
						star(core+(_dir(start)*Vector2(62+j*3,21+4*j)).rotated(j*.47),10,WHITE,a)
					star(core,53,WHITE,crest)
				elif clone:
					for j in [-1,1]:
						var q=core+Vector2(103*j,-33)*release
						card(q,j*.32*release,1.37,c if j==1 else ICE,a)
						star(q+Vector2(-17,-25),24,c,a)
					ray(core+Vector2(0,80),core-Vector2(0,152),8,c,crest)
					card(core+Vector2(0,35),0,.81,RED,release*a,true)
				else:
					var q=core+Vector2(0,19*cos(t*.34)-11)
					card(q,0.28*sin(rot),1.59,c,a)
					for i in 3:
						var v=_dir(i*TAU/3+rot*1.44)
						star(core+v*76,16,WHITE,a)
						shard(core+v*110,v.angle()+PI,1,c,a)
					arc2(q,88,21,-.31,rot,rot+4.5,6,c,a)
		"OssuaryTide":
			for j in 3:
				if (j==2)!=front:continue
				var x=Vector2(14,-43-j*19)
				var w=rot*1.7+j*1.45
				var r=212-106*release+11*j
				arc2(x,r,49+13*j,.19-j*.2,-w,-w+5.23,10-j*2,c,a)
				for i in 5:
					var h=i*.91-w
					var q=x+(_dir(h)*Vector2(r,49+13*j)).rotated(.19-j*.2)
					splint(q,h+PI*.5,.84+0.39*cos(h),c,a)
					star(q,9,WHITE,a)
			if front:blast(Vector2(-27,-73),f,c,124,-1.7,4)
		"MarrowFrenzy":
			if not front:
				for j in 13:
					var h=_win(t,1+j%4,31,7)
					var x=(j-6)*21
					var length=(257-abs(x)*.91+59*sin(1.4*j+rot*3))*h
					var q=Vector2(x,-27)
					var top=q+Vector2(-26+42*sin(rot*2+j),-length)
					stroke(q,top,Vector2(37*sin(rot*2.6+j*.72),-16),24,c if j%2 else GOLD,h)
					star(top,10,c,h)
			else:
				for i in 15:
					var h=fmod(i*.36+time*.053,1)
					var pt=Vector2(sin(7*i)*136*(1-.61*h),-23-247*h)
					if i%3==0:splint(pt,i+rot,1-h,GOLD,a)
					else:ray(pt,pt+Vector2(6,-31*h),3,GOLD,a)
				rumble(z,f,c,153)
		"StripToAmmo":
			var core=Vector2(80,-106)
			if not front:
				for j in 2:
					arc2(core,93+j*21,90+j*16,0,-rot+j*2,4-rot+j*2,6,c,a)
				glow(core,90,c,crest)
			else:
				for i in 5:
					var phi=TAU*i/5+rot
					var q=core+_dir(phi)*(101*(1-release)+37)
					splint(q,phi+1.5,1.24,c,(1-release)*a)
					var target2=core+Vector2((i-2)*48,-61+(i-2)*(i-2)*16)
					var h=smoothstep(13,21,t)
					var pt=core.lerp(target2,h)
					shard(pt,-.75+.17*i,1.3,c,a*release)
					star(pt+Vector2(17,-24),13,GOLD,a*release)
				blast(core,f,c,117,-.38,5)
		"SharedMarrow":
			var src=Vector2(14,-78)
			var dst=tether+Vector2(0,21)
			if not front:
				for i in [-1,1]:
					stroke(src,dst,Vector2(0,64*i),9,c,a)
					arc2(dst,110,107,0,rot+i*PI,rot+i*PI+2.7,5,c,release*a)
			else:
				for i in 12:
					var h=fmod(i*.173+t*.041,1)
					var q=src.lerp(dst,h)+Vector2(0,sin(PI*h)*52*(1 if i%2 else -1))
					star(q,6+6*sin(PI*h),WHITE,a)
				for q in [src,dst]:
					var r=1+.20*sin(t*.85)
					halo(q,34*r,rot,c,a,6)
					for side in [-1,1]:
						paint.draw_circle(q+Vector2(side*8,-6)*r,10*r,_col(RED,a))
					paint.draw_colored_polygon(PackedVector2Array([q+Vector2(-17,-4)*r,q+Vector2(0,15)*r,q+Vector2(17,-4)*r]),_col(RED,a))
					star(q+Vector2(-6,-10),6,WHITE,a)
func splint(p,angle,s,c,a):
	if a<.03 or s<.03:return
	var d=_dir(angle)*s
	var v=d.orthogonal()
	for i in 2:
		var color=_col(INK if i==0 else WHITE,a)
		paint.draw_line(p-d*12,p+d*12,color,(10-4*i)*s,true)
		for side in [-1,1]:
			for k in [-1,1]:paint.draw_circle(p+side*12*d+k*3*v,(6.7-2*i)*s,color)
	paint.draw_line(p-d*12+v,p+d*12+v,_col(c,a),2*s,true)
