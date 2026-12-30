// The tvOS icon and Top Shelf images from the launcher's own artwork (launcher/icon.swift; no game file is used).
//   xcrun swift icon.swift <shield.png> <Assets.xcassets>
import AppKit

let shield = NSImage(contentsOfFile: CommandLine.arguments[1])!
let assets = CommandLine.arguments[2], brand = assets + "/Icon.brandassets"

func json(_ dir: String, _ object: [String: Any]) throws {
    try FileManager.default.createDirectory(atPath: dir, withIntermediateDirectories: true)
    var o = object; o["info"] = ["author": "xcode", "version": 1]
    try JSONSerialization.data(withJSONObject: o, options: .prettyPrinted).write(to: URL(fileURLWithPath: dir + "/Contents.json"))
}
func png(_ path: String, _ w: Int, _ h: Int, ground: Bool, art: Bool) throws {
    let cg = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                       bitmapInfo: (ground ? CGImageAlphaInfo.noneSkipLast : .premultipliedLast).rawValue)!
    NSGraphicsContext.current = NSGraphicsContext(cgContext: cg, flipped: false)
    if ground { NSColor(srgbRed: 0.09, green: 0.12, blue: 0.23, alpha: 1).setFill(); NSRect(x: 0, y: 0, width: w, height: h).fill() }
    if art { let s = CGFloat(h) * 0.86; shield.draw(in: NSRect(x: (CGFloat(w) - s) / 2, y: (CGFloat(h) - s) / 2, width: s, height: s)) }
    try NSBitmapImageRep(cgImage: cg.makeImage()!).representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: path))
}
func images(_ dir: String, _ w: Int, _ h: Int, scales: [Int], ground: Bool, art: Bool) throws {
    try json(dir, ["images": scales.map { ["idiom": "tv", "scale": "\($0)x", "filename": "\($0)x.png"] }])
    for s in scales { try png("\(dir)/\(s)x.png", w * s, h * s, ground: ground, art: art) }
}
func stack(_ name: String, _ w: Int, _ h: Int, scales: [Int]) throws {
    let dir = "\(brand)/\(name).imagestack"
    try json(dir, ["layers": [["filename": "Front.imagestacklayer"], ["filename": "Back.imagestacklayer"]]])
    for (layer, ground) in [("Front", false), ("Back", true)] {
        try json("\(dir)/\(layer).imagestacklayer", [:])
        try images("\(dir)/\(layer).imagestacklayer/Content.imageset", w, h, scales: scales, ground: ground, art: !ground)
    }
}
try json(assets, [:])
try json(brand, ["assets": [
    ["idiom": "tv", "role": "primary-app-icon", "size": "400x240", "filename": "Small.imagestack"],
    ["idiom": "tv", "role": "primary-app-icon", "size": "1280x768", "filename": "Large.imagestack"],
    ["idiom": "tv", "role": "top-shelf-image", "size": "1920x720", "filename": "Shelf.imageset"],
    ["idiom": "tv", "role": "top-shelf-image-wide", "size": "2320x720", "filename": "ShelfWide.imageset"]]])
try stack("Small", 400, 240, scales: [1, 2])
try stack("Large", 1280, 768, scales: [1])
try images("\(brand)/Shelf.imageset", 1920, 720, scales: [1, 2], ground: true, art: true)
try images("\(brand)/ShelfWide.imageset", 2320, 720, scales: [1, 2], ground: true, art: true)
