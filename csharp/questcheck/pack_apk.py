"""Makes a signed .apk of native libraries, without Android's SDK.  pack_apk.py <out.apk> <key folder> <lib.so>...
   pack_apk.py --verify <file.apk>  checks the signature of any .apk (scheme v2, RSA with SHA-256)."""
import hashlib, os, struct, subprocess, sys, tempfile, zipfile

PACKAGE = "org.h3lib.questcheck"
ANDROID = "http://schemas.android.com/apk/res/android"
# The numbers are in the game's own manifest too.
IDS = {"label": 0x1010001, "name": 0x1010003, "hasCode": 0x101000C, "debuggable": 0x101000F, "exported": 0x1010010, "configChanges": 0x101001F,
       "value": 0x1010024, "minSdkVersion": 0x101020C, "versionCode": 0x101021B, "versionName": 0x101021C, "targetSdkVersion": 0x1010270,
       "extractNativeLibs": 0x10104EA}

# The same Android versions as the game, as they decide what an app may do.
MANIFEST = ("manifest", {"versionCode": 1, "versionName": "1.0", "package": PACKAGE}, [
    ("uses-sdk", {"minSdkVersion": 32, "targetSdkVersion": 34}, []),
    ("application", {"label": "H3Lib check", "hasCode": False, "debuggable": True, "extractNativeLibs": True}, [
        ("activity", {"label": "H3Lib check", "name": "android.app.NativeActivity", "exported": True, "configChanges": 0x3FFF}, [
            ("meta-data", {"name": "android.app.lib_name", "value": "questcheck"}, []),
            ("intent-filter", {}, [
                ("action", {"name": "android.intent.action.MAIN"}, []),
                ("category", {"name": "android.intent.category.LAUNCHER"}, [])])])])])


def binary_xml(root):
    names = sorted(IDS, key=IDS.get)
    texts = list(names)   # these come first, as the list of ids goes by position

    def text(s):
        if s not in texts:
            texts.append(s)
        return texts.index(s)

    space, prefix, body = text(ANDROID), text("android"), b""

    def node(kind, data):
        return struct.pack("<HHIIi", kind, 16, 16 + len(data), 1, -1) + data

    def element(name, attributes, children):
        out = b""
        for key, v in sorted(attributes.items(), key=lambda a: IDS.get(a[0], 1 << 32)):
            if isinstance(v, bool):
                raw, kind, data = -1, 0x12, 0xFFFFFFFF if v else 0
            elif isinstance(v, int):
                raw, kind, data = -1, 0x10, v
            else:
                raw = data = text(v)
                kind = 3
            out += struct.pack("<iiiHBBI", space if key in IDS else -1, text(key), raw, 8, 0, kind, data)
        start = node(0x102, struct.pack("<iiHHHHHH", -1, text(name), 20, 20, len(attributes), 0, 0, 0) + out)
        return start + b"".join(element(*c) for c in children) + node(0x103, struct.pack("<ii", -1, text(name)))

    body = node(0x100, struct.pack("<ii", prefix, space)) + element(*root) + node(0x101, struct.pack("<ii", prefix, space))
    packed, offsets = b"", []
    for s in texts:
        offsets.append(len(packed))
        packed += struct.pack("<H", len(s)) + s.encode("utf-16le") + b"\0\0"
    packed += b"\0" * (-len(packed) % 4)
    start = 28 + 4 * len(texts)
    pool = struct.pack("<HHIIIIII", 1, 28, start + len(packed), len(texts), 0, 0, start, 0) + struct.pack(f"<{len(texts)}I", *offsets) + packed
    ids = struct.pack("<HHI", 0x180, 8, 8 + 4 * len(names)) + struct.pack(f"<{len(names)}I", *(IDS[n] for n in names))
    return struct.pack("<HHI", 3, 8, 8 + len(pool) + len(ids) + len(body)) + pool + ids + body


def sized(data):
    return struct.pack("<I", len(data)) + data


def parts(data):
    at = 0
    while at < len(data):
        n = struct.unpack_from("<I", data, at)[0]
        yield data[at + 4:at + 4 + n]
        at += 4 + n


def digest(entries, directory, end):
    chunks = [s[i:i + (1 << 20)] for s in (entries, directory, end) for i in range(0, len(s), 1 << 20)]
    each = b"".join(hashlib.sha256(b"\xa5" + struct.pack("<I", len(c)) + c).digest() for c in chunks)
    return hashlib.sha256(b"\x5a" + struct.pack("<I", len(chunks)) + each).digest()


def openssl(*arguments, data=None):
    return subprocess.run(["openssl", *arguments], input=data, capture_output=True, check=True).stdout


def split(apk):
    end = apk.rindex(b"PK\5\6")
    directory = struct.unpack_from("<I", apk, end + 16)[0]
    return directory, end


def sign(apk, keys):
    key, cert = os.path.join(keys, "key.pem"), os.path.join(keys, "cert.pem")
    if not os.path.exists(cert):
        os.makedirs(keys, exist_ok=True)
        openssl("req", "-x509", "-newkey", "rsa:2048", "-nodes", "-sha256", "-days", "10000", "-subj", "/CN=H3Lib check", "-keyout", key, "-out", cert)
    directory, end = split(apk)
    signed = sized(sized(struct.pack("<I", 0x103) + sized(digest(apk[:directory], apk[directory:end], apk[end:]))))
    signed += sized(sized(openssl("x509", "-in", cert, "-outform", "DER"))) + sized(b"")
    signature = openssl("dgst", "-sha256", "-sign", key, data=signed)
    signer = sized(signed) + sized(sized(struct.pack("<I", 0x103) + sized(signature))) + sized(openssl("pkey", "-in", key, "-pubout", "-outform", "DER"))
    pair = struct.pack("<I", 0x7109871A) + sized(sized(signer))
    size = 8 + len(pair) + 24
    block = struct.pack("<Q", size) + struct.pack("<Q", len(pair)) + pair + struct.pack("<Q", size) + b"APK Sig Block 42"
    return apk[:directory] + block + apk[directory:end] + apk[end:end + 16] + struct.pack("<I", directory + len(block)) + apk[end + 20:]


def verify(apk):
    directory, end = split(apk)
    assert apk[directory - 16:directory] == b"APK Sig Block 42", "no signature of scheme v2 or newer"
    start = directory - struct.unpack_from("<Q", apk, directory - 24)[0] - 8
    at, found = start + 8, None
    while at < directory - 24:
        n, kind = struct.unpack_from("<QI", apk, at)
        if kind == 0x7109871A:
            found = apk[at + 12:at + 8 + n]
        at += 8 + n
    assert found, "no signature of scheme v2"
    now = digest(apk[:start], apk[directory:end], apk[end:end + 16] + struct.pack("<I", start) + apk[end + 20:])
    for signer in parts(next(parts(found))):
        signed, signatures, public = parts(signer)
        digests = {struct.unpack_from("<I", d)[0]: d[8:] for d in parts(next(parts(signed)))}
        assert digests.get(0x103) == now, "the content isn't what was signed"
        given = {struct.unpack_from("<I", s)[0]: s[8:] for s in parts(signatures)}[0x103]
        with tempfile.TemporaryDirectory() as folder:
            pub, sig = os.path.join(folder, "p"), os.path.join(folder, "s")
            open(pub, "wb").write(public)
            open(sig, "wb").write(given)
            openssl("dgst", "-sha256", "-verify", pub, "-keyform", "DER", "-signature", sig, data=signed)
    return "signature is right"


if __name__ == "__main__":
    if sys.argv[1] == "--verify":
        print(verify(open(sys.argv[2], "rb").read()))
        sys.exit()
    out, keys, *libraries = sys.argv[1:]
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("AndroidManifest.xml", binary_xml(MANIFEST))
        for library in libraries:
            z.write(library, "lib/arm64-v8a/" + os.path.basename(library))
    data = sign(open(out, "rb").read(), keys)
    open(out, "wb").write(data)
    print(f"{out}, {len(data) / 1e6:.1f} MB: {verify(data)}")
