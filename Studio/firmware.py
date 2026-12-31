"""Pocket Deck - RP2040-Zero, portrait OLED on GP28/GP27."""
import board, bitbangio, keypad, rotaryio, usb_hid, time, supervisor

import json
# Pocket Deck Studio v1
config=json.loads('''__CONFIG__''')
KEYS = (3,2,0,1,14,13,12,11,4,5,6,7,8)
pages=config["Pages"]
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

def send_screen(data):
    # A disconnected OLED should not disable the keyboard or volume control.
    global bus
    if bus is not None:
        try:
            bus.writeto(60,data)
        except OSError:
            bus.deinit()
            bus=None

def cmd(*data):
    send_screen(bytes((0,)+data))

def draw(page,active,caption):
    if bus is None:
        return
    frame[:] = bytes(1024)
    name,items=pages[page]["Title"],pages[page]["Keys"]
    text(name,32,5,2)
    for j in range(3):
        rect(9+16*j,20,14,3 if j==page else 1)
    for k in range(12):
        x,y=1+16*(k%4),30+22*(k//4)
        hot = active==k or items[k]["Mod"]==-2
        rect(x+1,y,12,19)
        rect(x,y+1,14,17)
        if not hot:
            rect(x+1,y+1,12,17,False)
        text(items[k]["Tile"],x+7,y+7,1,not hot)
    rect(4,116,56,1)
    text(caption,32,120)
    for i in range(8):
        cmd(0xb0+i,0,0x10)
        send_screen(b'\x40'+frame[128*i:128*i+128])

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
bus=None
try:
    bus=bitbangio.I2C(board.GP28,board.GP27,frequency=400000)
    if not bus.try_lock() or 60 not in bus.scan():
        bus.deinit()
        bus=None
except (OSError,RuntimeError,ValueError):
    if bus is not None:
        bus.deinit()
    bus=None
cmd(0xae,0xd5,0x80,0xa8,63,0xd3,0,0x40,0x8d,0x14,0x20,2,
    0xa1,0xc8,0xda,0x12,0x81,config["Contrast"],0xd9,0xf1,0xdb,0x40,0xa4,0xa6)
draw(0,-1,pages[0]["Footer"])
cmd(0xaf)
held=None
page=0
connected=False
last=dial.position
active=-1
caption=pages[page]["Footer"]
idle=time.monotonic()
redraw=False
asleep=False
keys.events.clear()
while True:
    now=time.monotonic()
    if supervisor.runtime.serial_connected and not connected:
        print("DECK READY | 45 controls | OLED", "0x3C" if bus is not None else "offline", "| encoder",dial.position)
    connected=supervisor.runtime.serial_connected
    event=keys.events.get()
    pos=dial.position
    action=None
    if event and event.key_number==12:
        if event.pressed:
            held=now
        elif held is not None:
            action=15 if now-held>=0.75 else 12
            held=None
    elif event and event.pressed:
        action=event.key_number
    elif held is not None and now-held>=0.75:
        held=None
        action=15
    elif pos!=last:
        action=14 if pos>last else 13
        last+=1 if pos>last else -1
    if action is not None:
        if asleep:
            cmd(0xaf)
            asleep=False
        idle=now
        redraw=True
        active=action
        item=pages[page]["Keys"][action] if action<15 else None
        if item is None or item["Mod"]==-2:
            page=(page+1)%3
            caption=pages[page]["Title"]
            active=15
        else:
            caption=item["Label"]
            if item["Mod"]!=-3:
                try:
                    tap(item["Mod"],item["Key"])
                except OSError:
                    caption="USB OFFLINE"
                    last=pos
    elif now-idle>config["Sleep"] and not asleep:
        cmd(0xae)
        asleep=True
    elif now-idle>1.2 and active!=-1:
        active=-1
        caption=pages[page]["Footer"]
        redraw=True
    if redraw and dial.position==last:
        draw(page,active,caption)
        redraw=False
    time.sleep(0.002)
