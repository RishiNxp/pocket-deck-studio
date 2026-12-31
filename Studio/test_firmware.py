"""Run generated firmware on fake hardware. Never import real HID or send keystrokes."""
from pathlib import Path
from types import SimpleNamespace as NS
import json
import runpy
import sys
from unittest.mock import patch


class StopSimulation(Exception):
    pass


class Sim:
    def __init__(self, display=True):
        self.t = 0
        self.position = 0
        self.writes = []
        self.reports = []
        self.display = display
        self.press = None

    def event(self):
        event, self.press = self.press, None
        return event

    def run(self, sequence):
        def sleep(seconds):
            self.t += seconds
            if seconds == 0.002:
                try:
                    next(sequence)
                except StopIteration:
                    raise StopSimulation

        def hid(page, usage):
            return NS(usage_page=page, usage=usage,
                      send_report=lambda data: self.reports.append((page, data)))

        bus = NS(try_lock=lambda: True, scan=lambda: [60] if self.display else [],
                 deinit=lambda: None,
                 writeto=lambda addr, data: self.writes.append(data))
        modules = dict(
            board=NS(**{"GP%d" % i: i for i in range(30)}),
            keypad=NS(Keys=lambda *a, **kw: NS(events=NS(clear=lambda: None, get=self.event))),
            rotaryio=NS(IncrementalEncoder=lambda *args: self),
            bitbangio=NS(I2C=lambda *a, **kw: bus),
            usb_hid=NS(devices=[hid(1, 6), hid(12, 1)]),
            supervisor=NS(runtime=NS(serial_connected=False)),
            time=NS(monotonic=lambda: self.t, sleep=sleep))
        with patch.dict(sys.modules, modules):
            try:
                runpy.run_path("release/test.py")
            except StopSimulation:
                pass

    def steps(self):
        defaults = json.loads(Path("Studio/default.json").read_text(encoding="utf-8-sig"))
        for page in defaults["Pages"]:
            for i in [*range(11), 12, 13, 14, 11]:
                key = page["Keys"][i]
                self.reports.clear()
                if i < 13:
                    self.press = NS(key_number=i, pressed=True)
                    yield
                    self.press = NS(key_number=i, pressed=False)
                else:
                    self.position += 1 if i == 14 else -1
                yield
                if key["Mod"] == -2:
                    assert not self.reports
                else:
                    consumer = key["Mod"] == -1
                    report = (bytes([key["Key"], 0]) if consumer else
                              bytes([key["Mod"], 0, key["Key"], 0, 0, 0, 0, 0]))
                    page_id = 12 if consumer else 1
                    assert self.reports == [(page_id, report), (page_id, bytes(len(report)))], key
        self.press = NS(key_number=12, pressed=True)
        yield
        self.t += 1
        yield
        self.press = NS(key_number=12, pressed=False)
        yield
        assert not self.reports
        self.t += 100
        yield
        if self.display:
            assert self.writes[-1] == b"\0\xae"
        self.press = NS(key_number=0, pressed=True)
        yield
        assert self.reports[0] == (1, bytes([1, 0, 6, 0, 0, 0, 0, 0]))
        if self.display:
            assert b"\0\xaf" in self.writes[-18:]
        else:
            assert not self.writes


for present in (True, False):
    sim = Sim(present)
    sim.run(sim.steps())
print("PASS firmware: all 45 controls, release reports, hold, sleep, wake, missing OLED")
