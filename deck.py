"""Pocket Deck - RP2040-Zero, portrait OLED on GP28/GP27."""
import board, bitbangio, keypad, rotaryio, usb_hid, time, supervisor

# Key order is left to right, starting at the top. Change labels and
# actions here. Each action is (tile, caption, modifier, HID usage).
# -1 means consumer control. Other modifiers: Ctrl 1, Shift 2, Alt 4, Win 8.
DIRECTION = 1
KEYS = (3,2,0,1,14,13,12,11,4,5,6,7,8)
pages = (
 ("MEDIA", (
 ("<<","PREVIOUS",-1,182), (">I","PLAY PAUSE",-1,205), (">>","NEXT",-1,181), ("MU","MUTE",-1,226),
 ("EX","EXPLORER",8,8), ("SS","SNIP",10,22), ("CB","CLIPBOARD",8,25), ("DS","DESKTOP",8,7),
 ("<","TILE LEFT",8,80), (">","TILE RIGHT",8,79), ("TV","TASK VIEW",8,43))),
 ("EDIT", (
 ("CP","COPY",1,6), ("PA","PASTE",1,25), ("CT","CUT",1,27), ("AL","SELECT ALL",1,4),
 ("UN","UNDO",1,29), ("RE","REDO",1,28), ("SV","SAVE",1,22), ("FD","FIND",1,9),
 ("B","BOLD",1,5), ("I","ITALIC",1,12), ("U","UNDERLINE",1,24))),
 ("WEB", (
 ("<","BACK",4,80), (">","FORWARD",4,79), ("RF","REFRESH",1,21), ("AD","ADDRESS",1,15),
 ("NT","NEW TAB",1,23), ("RT","REOPEN TAB",3,23), ("PT","PREV TAB",3,43), ("NX","NEXT TAB",1,43),
 ("-","ZOOM OUT",1,45), ("+","ZOOM IN",1,46), ("1X","RESET ZOOM",1,39)))
)
# 3 x 5 bitmap alphabet
font = dict(zip("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789<>+- /",
 ("25755","65656","34443","65556","74647","74644","34553","55755","72227","11152",
  "55655","44447","57755","57775","25552","65644","25573","65655","34216","72222",
  "55557","55552","55775","55255","55222","71247","75557","26227","71247","71217",
  "55711","74617","64757","71122","75757","75713","12421","42124","02720","00700","00000","11244")))
frame = bytearray(1024)
def rect(x,y,w,h,on=True):
    for col in range(x,x+w):
        pos = (7-col//8)*128+y
        mask = 128 >> (col%8)
        for i in range(pos,pos+h):
            if on:
                frame[i] |= mask
            else:
                frame[i] &= 255-mask

def text(label,cx,y,size=1,on=True):
    x=cx-(len(label)*4-1)*size//2
    for c in label:
        for r,bits in enumerate(font[c]):
            for j in range(3):
                if int(bits) & (4>>j):
                    rect(x+j*size,y+r*size,size,size,on)
        x+=4*size

def cmd(*data):
    bus.writeto(60,bytes((0,)+data))

def draw(page,active,caption):
    frame[:] = bytes(1024)
    name,items=pages[page]
    text(name,32,5,2)
    for j in range(3):
        rect(9+16*j,20,14,3 if j==page else 1)
    for k in range(12):
        x,y=1+16*(k%4),30+22*(k//4)
        hot = active==k or k==11
        rect(x+1,y,12,19)
        rect(x,y+1,14,17)
        if not hot:
            rect(x+1,y+1,12,17,False)
        if k==11:
            for j in range(3):
                rect(x+3+j*3,y+9,2,2,False)
        else:
            text(items[k][0],x+7,y+7,1,not hot)
    rect(4,116,56,1)
    text(caption,32,120)
    for i in range(8):
        cmd(0xb0+i,0,0x10)
        bus.writeto(60,b'\x40'+frame[128*i:128*i+128])

def device(page,usage):
    return next(d for d in usb_hid.devices if d.usage_page==page and d.usage==usage)

keyboard=device(1,6)
media=device(12,1)
def report(mod,key):
    if mod==-1:
        return media,bytes((key&255,key>>8))
    return keyboard,bytes((mod,0,key,0,0,0,0,0))

def tap(mod,key):
    dev,data=report(mod,key)
    try:
        dev.send_report(data)
        time.sleep(0.012)
    finally:
        dev.send_report(bytes(len(data)))

keys=keypad.Keys(tuple(getattr(board,"GP%d"%n) for n in KEYS),
                 value_when_pressed=False,pull=True,interval=0.015,debounce_threshold=2)
dial=rotaryio.IncrementalEncoder(board.GP10,board.GP9)
bus=bitbangio.I2C(board.GP28,board.GP27,frequency=400000)
assert bus.try_lock()
assert 60 in bus.scan()
cmd(0xae,0xd5,0x80,0xa8,63,0xd3,0,0x40,0x8d,0x14,0x20,2,
    0xa1,0xc8,0xda,0x12,0x81,0x58,0xd9,0xf1,0xdb,0x40,0xa4,0xa6)
# Validate every page and report without issuing shortcuts.
for i in (2,1,0):
    assert len(pages[i][1])==11
    for tile,label,mod,key in pages[i][1]:
        assert len(report(mod,key)[1])==(2 if mod==-1 else 8)
        assert all(c in font for c in label)
    draw(i,-1,"VOL / MUTE")
cmd(0xaf)
page=0
connected=False
last=dial.position
active=-1
caption="VOL / MUTE"
idle=time.monotonic()
redraw=False
asleep=False
keys.events.clear()
while True:
    now=time.monotonic()
    if supervisor.runtime.serial_connected and not connected:
        print("DECK READY | 33 actions | OLED 0x3C | encoder",dial.position)
    connected=supervisor.runtime.serial_connected
    event=keys.events.get()
    pos=dial.position
    if event and event.pressed or pos!=last:
        if asleep:
            cmd(0xaf)
            asleep=False
        idle=now
        redraw=True
        try:
            if event and event.pressed:
                active=event.key_number
                if active==11:
                    page=(page+1)%3
                    caption=pages[page][0]
                elif active==12:
                    tap(-1,226)
                    caption="MUTE"
                else:
                    _,caption,mod,key=pages[page][1][active]
                    tap(mod,key)
            else:
                up=(pos-last)*DIRECTION>0
                last+=DIRECTION if up else -DIRECTION
                tap(-1,233 if up else 234)
                active=12
                caption="VOLUME +" if up else "VOLUME -"
        except OSError:
            caption="USB OFFLINE"
            last=pos
    elif now-idle>90 and not asleep:
        cmd(0xae)
        asleep=True
    elif now-idle>1.2 and active!=-1:
        active=-1
        caption="VOL / MUTE"
        redraw=True
    if redraw and dial.position==last:
        draw(page,active,caption)
        redraw=False
    time.sleep(0.002)
