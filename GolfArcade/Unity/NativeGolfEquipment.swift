import Foundation
import UIKit
import SceneKit
import simd

/// The four actual golf meshes, exported from blender/scripts/golf_clubs.py.
/// Metres; origin is the original grip socket. Butt +Y, shaft down -Y, toe +X,
/// striking face +Z. Keep this root at the hand socket before applying a display pose.
@MainActor enum NativeGolfEquipment {
    struct Finish: Decodable {
        let name: String, color: [Float], metallic: Float, roughness: Float
        let texture: String?
        let indices: [UInt32]
    }
    struct Asset: Decodable {
        let id: String, positions: [Float], normals: [Float], materials: [Finish]
        let soleY: Float, loftDegrees: Float
        let uvs: [Float]?
    }
    static var locate: (_ name: String, _ ext: String) -> URL? = { name, ext in
        Bundle.main.url(forResource: name, withExtension: ext)
    }
    private static var assets: [String: Asset] = [:]
    static func asset(_ id: String) -> Asset? {
        let families = ["Driver", "Iron", "Wedge", "Putter"]
        var keys = families
        for style in ["hockey", "slugger", "balloon", "candy", "candycane"] {
            for family in families { keys.append(style + "_" + family) }
        }
        keys.append("candycane_Racket")   // racket.candycane in Racket_Classic's own frame (X across, Y shaft, Z face; grip centre at 0)
        let key = keys.first { $0.caseInsensitiveCompare(id) == .orderedSame }
        guard let key else { return nil }
        if let a = assets[key] { return a }
        guard let u = locate("NativeGolfEquipment_" + key, "json"), let d = try? Data(contentsOf: u),
              let a = try? JSONDecoder().decode(Asset.self, from: d),
              a.positions.count == a.normals.count, a.positions.count % 3 == 0 else { return nil }
        assets[key] = a; return a
    }
    /// Returns a fresh independently tintable node. A reward tint preserves the authored
    /// roughness/metal identity; rubber, scorelines and white alignment marks stay legible.
    static func make(_ id: String, tint: SIMD3<Float>? = nil) -> SCNNode? {
        guard let a = asset(id) else { return nil }
        func source(_ values: [Float], _ semantic: SCNGeometrySource.Semantic) -> SCNGeometrySource {
            let data = values.withUnsafeBytes { Data($0) }
            return SCNGeometrySource(data: data, semantic: semantic, vectorCount: values.count / 3,
                usesFloatComponents: true, componentsPerVector: 3, bytesPerComponent: 4, dataOffset: 0, dataStride: 12)
        }
        let count = a.positions.count / 3
        var elements: [SCNGeometryElement] = [], materials: [SCNMaterial] = []
        for finish in a.materials {
            guard finish.indices.count % 3 == 0, finish.indices.allSatisfy({ Int($0) < count }), finish.color.count == 3 else { return nil }
            let data = finish.indices.withUnsafeBytes { Data($0) }
            elements.append(SCNGeometryElement(data: data, primitiveType: .triangles,
                primitiveCount: finish.indices.count / 3, bytesPerIndex: 4))
            let m = SCNMaterial(); m.name = "CLUB " + finish.name; m.lightingModel = .physicallyBased
            let authored = SIMD3<Float>(finish.color[0], finish.color[1], finish.color[2])
            let c = ["grip", "groove", "white"].contains(finish.name) ? authored : (tint ?? authored)
            m.diffuse.contents = CGColor(red: CGFloat(c.x), green: CGFloat(c.y), blue: CGFloat(c.z), alpha: 1)
            m.metalness.contents = finish.metallic; m.roughness.contents = finish.roughness
            if let texture = finish.texture, !texture.isEmpty,
               let url = locate("Cosmetic_" + texture, "png") {
                m.multiply.contents = m.diffuse.contents; m.diffuse.contents = url
                m.diffuse.wrapS = .repeat; m.diffuse.wrapT = .repeat
            }
            m.isDoubleSided = false; materials.append(m)
        }
        var sources = [source(a.positions, .vertex), source(a.normals, .normal)]
        if let uv = a.uvs, uv.count == count * 2 {
            sources.append(SCNGeometrySource(data: uv.withUnsafeBytes { Data($0) }, semantic: .texcoord, vectorCount: count,
                usesFloatComponents: true, componentsPerVector: 2, bytesPerComponent: 4, dataOffset: 0, dataStride: 8))
        }
        let geometry = SCNGeometry(sources: sources, elements: elements)
        geometry.materials = materials
        let node = SCNNode(geometry: geometry); node.name = "nativeGolfEquipment_" + a.id
        node.setValue(a.soleY, forKey: "clubSoleY"); node.setValue(a.loftDegrees, forKey: "clubLoftDegrees")
        return node
    }
}

/// Original equipment is shared with Unity's bound FBXs, with the same grip-local geometry.
@MainActor enum PartyCosmeticPreview {
    static func clubAsset(_ id: String) -> String {
        let style = ["party.hockey", "party.slugger", "party.balloon", "party.candy", "party.candycane"].contains(id) ? String(id.dropFirst(6)) : nil
        return style.map { $0 + "_Iron" } ?? "Iron"
    }
    static func extraColours(_ id: String) -> (String, String)? {
        switch id {
        case "extra.mint": return ("23C8A5", "173247")
        case "extra.neon": return ("7748CB", "EFFF62")
        case "extra.caramel": return ("BA783F", "FFF0D6")
        default: return nil
        }
    }
    static func ballMaterial(_ id: String, sport: Sport = .golf) -> SCNMaterial {
        let m = SCNMaterial(); m.lightingModel = .physicallyBased; m.roughness.contents = 0.3
        if sport == .bowling, id == LockerCatalog.standardID {   // the club ball's teal
            m.diffuse.contents = CGColor(red: 0.30, green: 0.41, blue: 0.40, alpha: 1); m.roughness.contents = 0.15; return m
        }
        if ["ball.orbit", "ball.melon", "ball.checker", "ball.sunset", "bowl.candycane"].contains(id),
           let u = NativeGolfEquipment.locate(id.replacingOccurrences(of: ".", with: "_"), "png") {
            m.diffuse.contents = u
        } else { m.diffuse.contents = CGColor(gray: 0.97, alpha: 1) }
        return m
    }
    private static func snapshot(_ node: SCNNode, target: SIMD3<Float>, span: Double) -> UIImage? {
        let scene = SCNScene(); scene.rootNode.addChildNode(node)
        let camera = SCNNode(); camera.camera = SCNCamera(); camera.camera?.usesOrthographicProjection = true
        camera.camera?.orthographicScale = span; camera.position = SCNVector3(target.x, target.y, target.z + 3)
        camera.look(at: SCNVector3(target)); scene.rootNode.addChildNode(camera)
        let key = SCNNode(); key.light = SCNLight(); key.light?.type = .omni; key.light?.intensity = 1100
        key.position = SCNVector3(-1, 2, 3); scene.rootNode.addChildNode(key)
        let fill = SCNNode(); fill.light = SCNLight(); fill.light?.type = .ambient; fill.light?.intensity = 650; scene.rootNode.addChildNode(fill)
        scene.background.contents = CGColor(red: 0.88, green: 0.94, blue: 0.92, alpha: 1)
        let r = SCNRenderer(device: nil, options: nil); r.scene = scene; r.pointOfView = camera
        return r.snapshot(atTime: 0, with: CGSize(width: 240, height: 240), antialiasingMode: .multisampling4X)
    }
    static func clubThumbnail(_ id: String) -> UIImage? {
        guard let node = NativeGolfEquipment.make(clubAsset(id)) else { return nil }
        node.eulerAngles.z = -.pi / 7
        return snapshot(node, target: SIMD3(-0.16, -0.43, 0), span: 0.65)
    }
    static func ballThumbnail(_ id: String, sport: Sport = .golf) -> UIImage? {
        if sport == .bowling, id == "bowl.candycane" {   // in the game this "ball" is a J-shaped cane, not a round ball with a candy skin
            let tilt = SCNNode(); tilt.addChildNode(bowlingCane()); tilt.eulerAngles.z = .pi / 9
            return snapshot(tilt, target: SIMD3(0.085, -0.02, 0), span: 0.34)
        }
        let n = SCNNode(geometry: SCNSphere(radius: 0.28)); n.geometry?.materials = [ballMaterial(id, sport: sport)]
        return snapshot(n, target: .zero, span: 0.38)
    }
    /// LOCKER 12-04 (Adnan: "the candy cane ball shows up as a bowling ball in the locker when u equip"): bowling's Candy Cane is drawn
    /// in the game as a real cane (Unity's CandyCaneBall, Resources/CandyCane/BowlCane). This is that mesh's own sweep
    /// (work/candy-cane-cosmetics/frostbite/build_bowl_frost.py: the butt at y -0.30, a 0.42 m shaft, a half-circle crook of radius 0.075,
    /// a 0.085 m tail, the tube 0.032 -> 0.034 m, v = arc length / 0.19) and its stripe tile (red, white, a thin green line), built here
    /// so the app carries no extra file. Seen side-on: +Y up the shaft, the crook curling toward +X.
    static func bowlingCane() -> SCNNode {
        let butt: Float = -0.30, shaft: Float = 0.42, r0: Float = 0.032, r1: Float = 0.034, ra: Float = 0.075, tail: Float = 0.085, pitch: Float = 0.19
        let seg = 28
        var path: [(c: SIMD3<Float>, t: SIMD3<Float>, r: Float, s: Float)] = []
        func ease(_ a: Float, _ b: Float, _ x: Float) -> Float { let t = max(0, min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t) }
        // the butt dome, the shaft, the crook, the tail, the tip dome
        for j in stride(from: 5, through: 1, by: -1) { let a = Float.pi / 2 * Float(j) / 6; path.append((SIMD3(0, butt - r0 * 0.6 * sin(a), 0), SIMD3(0, 1, 0), r0 * cos(a), -r0 * 0.6 * sin(a))) }
        for i in 0...28 { let s = shaft * Float(i) / 28; path.append((SIMD3(0, butt + s, 0), SIMD3(0, 1, 0), r0 + (r1 - r0) * ease(shaft - 0.1, shaft, s), s)) }
        for i in 1...28 { let th = Float.pi * Float(i) / 28; path.append((SIMD3(ra - ra * cos(th), butt + shaft + ra * sin(th), 0), SIMD3(sin(th), cos(th), 0), r1, shaft + ra * th)) }
        let s0 = shaft + ra * .pi
        for i in 1...6 { let s = tail * Float(i) / 6; path.append((SIMD3(2 * ra, butt + shaft - s, 0), SIMD3(0, -1, 0), r1, s0 + s)) }
        for j in 1...5 { let a = Float.pi / 2 * Float(j) / 6; path.append((SIMD3(2 * ra, butt + shaft - tail - r1 * sin(a), 0), SIMD3(0, -1, 0), r1 * cos(a), s0 + tail + r1 * sin(a))) }
        var positions: [Float] = [], normals: [Float] = [], uvs: [Float] = [], indices: [UInt32] = []
        for p in path {
            let n = simd_normalize(simd_cross(SIMD3<Float>(0, 0, 1), p.t))
            for k in 0...seg {
                let a = 2 * Float.pi * Float(k) / Float(seg), out = cos(a) * n + sin(a) * SIMD3<Float>(0, 0, 1), v = p.c + p.r * out
                positions += [v.x, v.y, v.z]; normals += [out.x, out.y, out.z]; uvs += [1 - Float(k) / Float(seg), p.s / pitch]   // (the game's helix hand)
            }
        }
        let row = UInt32(seg + 1)
        for i in 0..<UInt32(path.count - 1) { for k in 0..<UInt32(seg) {
            let a = i * row + k, b = a + 1, c = a + row, d = c + 1
            indices += [a, b, c, b, d, c]
        } }
        func source(_ values: [Float], _ semantic: SCNGeometrySource.Semantic, _ n: Int) -> SCNGeometrySource {
            SCNGeometrySource(data: values.withUnsafeBytes { Data($0) }, semantic: semantic, vectorCount: values.count / n,
                usesFloatComponents: true, componentsPerVector: n, bytesPerComponent: 4, dataOffset: 0, dataStride: 4 * n)
        }
        let geometry = SCNGeometry(sources: [source(positions, .vertex, 3), source(normals, .normal, 3), source(uvs, .texcoord, 2)],
            elements: [SCNGeometryElement(data: indices.withUnsafeBytes { Data($0) }, primitiveType: .triangles, primitiveCount: indices.count / 3, bytesPerIndex: 4)])
        // (Blinn: under the tile's lights a physically based surface washes the red out to pink, as the round balls' tiles show)
        let m = SCNMaterial(); m.lightingModel = .blinn; m.isDoubleSided = true
        let gloss = MatchHeroSurfaces.blinn(0.8); m.specular.contents = CGColor(gray: gloss.specular, alpha: 1); m.shininess = gloss.shininess
        m.diffuse.contents = caneStripes; m.diffuse.wrapS = .repeat; m.diffuse.wrapT = .repeat
        geometry.materials = [m]
        let node = SCNNode(geometry: geometry); node.name = "bowlingCane"
        return node
    }
    /// The cane's stripe tile (Unity's Cosmetics/Cosmetic_candycane): diagonal bands, two repeats a tile: red, white, a thin green line, white.
    private static let caneStripes: CGImage? = {
        let n = 256
        var px = [UInt8](repeating: 255, count: n * n * 4)
        for y in 0..<n { for x in 0..<n {
            let p = (2 * (Double(x) + Double(y)) / Double(n)).truncatingRemainder(dividingBy: 1)
            let c: (UInt8, UInt8, UInt8) = p < 0.42 ? (212, 14, 28) : p >= 0.5 && p < 0.57 ? (6, 179, 143) : (246, 246, 241)
            let i = (y * n + x) * 4; px[i] = c.0; px[i + 1] = c.1; px[i + 2] = c.2
        } }
        guard let provider = CGDataProvider(data: Data(px) as CFData) else { return nil }
        return CGImage(width: n, height: n, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: n * 4, space: CGColorSpace(name: CGColorSpace.sRGB) ?? CGColorSpaceCreateDeviceRGB(),
            bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.noneSkipLast.rawValue), provider: provider, decode: nil, shouldInterpolate: true, intent: .defaultIntent)
    }()
    /// The racket skins' own mesh (Racket_Classic frame), or nil for the classic racket (its tile is the hero holding it).
    static func racketAsset(_ id: String) -> String? { id == "racket.candycane" ? "candycane_Racket" : nil }
    static func racketThumbnail(_ id: String) -> UIImage? {
        guard let name = racketAsset(id), let node = NativeGolfEquipment.make(name) else { return nil }
        node.eulerAngles.z = -.pi / 6
        return snapshot(node, target: SIMD3(0.06, 0.22, 0), span: 0.78)
    }
}
