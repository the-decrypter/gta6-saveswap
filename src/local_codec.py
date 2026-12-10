"""Bounded raw LZ4 decoder for Xbox story saves. Offsets may overlap their output."""
def unpack_block(data, expected):
    if expected < 1 or expected > 128 * 1024 * 1024:
        raise ValueError("Invalid decoded size.")
    pos = 0
    result = bytearray()

    def length(n):
        nonlocal pos
        if n == 15:
            while pos < len(data):
                extra = data[pos]
                pos += 1
                n += extra
                if extra != 255:
                    break
            else:
                raise ValueError("Incomplete LZ4 length.")
        return n

    while pos < len(data):
        token = data[pos]
        pos += 1
        count = length(token >> 4)
        if pos + count > len(data) or count > expected - len(result):
            raise ValueError("Invalid literal run.")
        result.extend(data[pos:pos + count])
        pos += count
        if pos == len(data):
            break
        if pos + 2 > len(data):
            raise ValueError("Missing match offset.")
        distance = int.from_bytes(data[pos:pos + 2], "little")
        pos += 2
        count = 4 + length(token & 15)
        if distance == 0 or distance > len(result) or count > expected - len(result):
            raise ValueError("Invalid match run.")
        start = len(result) - distance
        pattern = result[start:start + min(distance, count)]
        repeats, tail = divmod(count, len(pattern))
        result.extend(pattern * repeats)
        result.extend(pattern[:tail])
    if len(result) != expected:
        raise ValueError("Decoded size differs from the slot header.")
    return bytes(result)
