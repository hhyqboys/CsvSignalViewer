#!/usr/bin/env python3
"""生成 10 份模拟实时数据 CSV（与 TestingSoftware 实时记录格式一致）。"""
import math
import os
import random
from datetime import datetime, timedelta

OUT_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "SampleData")

HEADER = ("时间,时间戳(ms),蓝牙地址,SN,事件,详情,帧号,"
          "母线电流(A),转速(RPM),电机温度(℃),故障码,历史故障码,Iq(A),Id(A),相电流(A)")

CASES = [
    # sn, mac, frames, interval_ms, failed, sound
    ("MSM0005-0001", "AA:BB:CC:11:22:01", 720, 15, False, "normal"),
    ("MSM0005-0002", "AA:BB:CC:11:22:02", 640, 16, False, "normal"),
    ("MSM0005-0003", "AA:BB:CC:11:22:03", 780, 18, True, "overheat"),
    ("MSM0005-0004", "AA:BB:CC:11:22:04", 560, 15, False, "light"),
    ("MSM0005-0005", "AA:BB:CC:11:22:05", 800, 20, False, "normal"),
    ("MSM0005-0006", "AA:BB:CC:11:22:06", 660, 16, True, "overcurrent"),
    ("MSM0005-0007", "AA:BB:CC:11:22:07", 700, 17, False, "noise"),
    ("MSM0005-0008", "AA:BB:CC:11:22:08", 580, 15, True, "stall"),
    ("MSM0005-0009", "AA:BB:CC:11:22:09", 760, 18, False, "normal"),
    ("MSM0005-0010", "AA:BB:CC:11:22:10", 620, 16, False, "light"),
]


def fmt(value, digits=3):
    text = f"{value:.{digits}f}"
    return text.rstrip("0").rstrip(".") if "." in text else text


def build(case, index):
    sn, mac, frames, interval_ms, failed, kind = case
    start = datetime(2026, 12, 10, 9, 30, 0) + timedelta(minutes=index * 7, seconds=index * 13)
    stamp = int(start.timestamp() * 1000)
    lines = [HEADER]

    def row(t_ms, frame, event, detail, bus, rpm, temp, fault, history, iq, idd):
        phase = math.sqrt(iq * iq + idd * idd)
        lines.append(",".join([
            (start + timedelta(milliseconds=t_ms)).strftime("%Y-%m-%d %H:%M:%S.%f")[:-3],
            str(stamp + t_ms),
            mac, sn, event, detail, str(frame),
            fmt(bus), fmt(rpm, 0), fmt(temp, 1), fault, history, fmt(iq), fmt(idd), fmt(phase),
        ]))

    row(0, 0, "开始测试", f"配置 MSM0005 测试开始 case={index + 1}", 0, 0, 25, "0x0000", "0x0000", 0, 0)

    for frame in range(1, frames + 1):
        t_ms = frame * interval_ms
        p = frame / frames
        spin = min(1.0, p * 4)
        base_rpm = 1500 * spin
        noise = random.gauss(0, 1)

        bus = 3.6 + 1.2 * math.sin(p * math.pi * 2) + noise * 0.08
        rpm = base_rpm + 40 * math.sin(p * math.pi * 6) + noise * 6
        temp = 25 + 12 * p + noise * 0.3
        fault = "0x0000"
        history = "0x0000"

        if kind == "overheat" and p > 0.55:
            temp = 25 + 45 * p + noise
            if p > 0.75:
                fault = "0x0004"
                history = "0x0004"
        if kind == "overcurrent" and p > 0.6:
            bus = 9.5 + 1.5 * math.sin(p * 9) + noise * 0.3
            if p > 0.8:
                fault = "0x0002"
                history = "0x0002"
        if kind == "stall" and p > 0.65:
            rpm = max(0, 1500 * (1 - (p - 0.65) * 2.6))
            bus = 11 + noise * 0.4
            if p > 0.85:
                fault = "0x0001"
                history = "0x0001"
        if kind == "noise":
            bus += random.gauss(0, 0.35)
            rpm += random.gauss(0, 25)
        if kind == "light":
            bus = 2.2 + 0.4 * math.sin(p * math.pi * 2) + noise * 0.05

        iq = bus * 0.9 + noise * 0.05
        idd = -0.15 * iq + noise * 0.03

        row(t_ms, frame, "", "", bus, rpm, temp, fault, history, iq, idd)

    final = "测试失败" if failed else "测试成功"
    tail = frames * interval_ms + interval_ms
    row(tail, frames + 1, final, "判定：故障码 0x0004" if failed else "判定：全部项通过",
        0, 0, 25, "0x0000", "0x0000", 0, 0)

    name = f"RT_{mac.replace(':', '')[-12:].replace(':', '')}_{sn}_{start.strftime('%Y%m%d_%H%M%S')}.csv"
    with open(os.path.join(OUT_DIR, name), "w", encoding="utf-8", newline="") as fh:
        fh.write("\n".join(lines) + "\n")
    return name, len(lines) - 1


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    random.seed(20261210)
    for index, case in enumerate(CASES):
        name, count = build(case, index)
        print(f"{name}  {count} 行")


if __name__ == "__main__":
    main()
