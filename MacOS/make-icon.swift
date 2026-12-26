// swift make-icon.swift <picture> <iconset folder>: the picture on Apple's icon grid (a rounded square of
// 824 of 1024 points), in every size an .icns file holds. The source is pixel art, so it is enlarged without smoothing.
import AppKit

let picture = NSImage(contentsOfFile: CommandLine.arguments[1])!.cgImage(forProposedRect: nil, context: nil, hints: nil)!
let folder = URL(fileURLWithPath: CommandLine.arguments[2])
try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
for points in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let size = points * scale, side = CGFloat(size) * 824 / 1024, edge = (CGFloat(size) - side) / 2
        let context = CGContext(data: nil, width: size, height: size, bitsPerComponent: 8, bytesPerRow: 0,
                                space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        let area = CGRect(x: edge, y: edge, width: side, height: side)
        context.addPath(CGPath(roundedRect: area, cornerWidth: side * 0.225, cornerHeight: side * 0.225, transform: nil))
        context.clip()
        context.interpolationQuality = side > CGFloat(picture.width) ? .none : .high
        context.draw(picture, in: area)
        let name = scale == 1 ? "icon_\(points)x\(points).png" : "icon_\(points)x\(points)@2x.png"
        try NSBitmapImageRep(cgImage: context.makeImage()!).representation(using: .png, properties: [:])!.write(to: folder.appendingPathComponent(name))
    }
}
