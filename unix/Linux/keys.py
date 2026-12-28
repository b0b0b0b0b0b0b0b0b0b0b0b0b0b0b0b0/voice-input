import re, struct, sys, time

for _ in range(200):
    found = re.search(r'N: Name="voice-input".*?H: Handlers=.*?(event\d+)', open("/proc/bus/input/devices").read(), re.S)
    if found:
        break
    time.sleep(0.02)
else:
    sys.exit("клавиатура не появилась")
for _ in range(50):
    try:
        device = open("/dev/input/" + found[1], "rb", buffering=0)
        break
    except FileNotFoundError:
        time.sleep(0.01)
keys = []
while len(keys) < 4:
    _, _, kind, code, value = struct.unpack("qqHHi", device.read(24))
    if kind == 1:
        keys.append((code, value))
print(keys)
sys.exit(keys != [(42, 1), (110, 1), (110, 0), (42, 0)])
