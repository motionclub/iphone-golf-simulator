import AVFoundation
@preconcurrency import MultipeerConnectivity
import SwiftUI
import VideoToolbox

/// A display link independent of the party and matchmaking transports.
@MainActor @Observable
final class NearbyPlayScreen {
    static let shared = NearbyPlayScreen()
    private static let service = "motionscreen"
    private static let ready = Data([0])
    private static let standby = Data([1])
    private static let frameAcknowledgment: UInt8 = 4

    struct Device: Identifiable {
        let peer: MCPeerID
        var id: MCPeerID { peer }
        var name: String { peer.displayName }
    }

    private(set) var discovered: [Device] = []
    private(set) var pairedName: String?
    private(set) var receiving = false
    private(set) var showingPicture = false
    private(set) var connecting = false
    private(set) var message: String?
    private(set) var invitation: Device?
    private(set) var selectedForGame = false
    private(set) var castingMatch = false

    @ObservationIgnored private let peer = MCPeerID(displayName: String(UIDevice.current.name.prefix(22)))
    @ObservationIgnored private let delegate = ScreenPeerDelegate()
    @ObservationIgnored private var session: MCSession?
    @ObservationIgnored private var browser: MCNearbyServiceBrowser?
    @ObservationIgnored private var advertiser: MCNearbyServiceAdvertiser?
    @ObservationIgnored private var invitationReply: ((Bool, MCSession?) -> Void)?
    @ObservationIgnored private var previousIdleTimerSetting = false
    @ObservationIgnored private var invited: MCPeerID?
    @ObservationIgnored private var timeout: Task<Void, Never>?
    @ObservationIgnored fileprivate let video = ScreenVideo()
    @ObservationIgnored private var lastPacket = ContinuousClock.now
    @ObservationIgnored private var monitor: Task<Void, Never>?

    var availableForGame: Bool { selectedForGame && pairedName != nil }
    var layer: AVSampleBufferDisplayLayer { video.layer }

    func browse() {
        guard browser == nil, pairedName == nil, !receiving else { return }
        message = nil
        let browser = MCNearbyServiceBrowser(peer: peer, serviceType: Self.service)
        browser.delegate = delegate
        self.browser = browser
        browser.startBrowsingForPeers()
    }

    func stopBrowsing() {
        browser?.stopBrowsingForPeers()
        browser = nil
        discovered = []
        if connecting && !receiving { disconnect() }
    }

    func receive() {
        disconnect()
        receiving = true
        previousIdleTimerSetting = UIApplication.shared.isIdleTimerDisabled
        UIApplication.shared.isIdleTimerDisabled = true
        let advertiser = MCNearbyServiceAdvertiser(peer: peer, discoveryInfo: nil, serviceType: Self.service)
        self.advertiser = advertiser
        advertiser.delegate = delegate
        advertiser.startAdvertisingPeer()
        SportsDisplays.shared.phoneOrientationChanged()
    }

    func connect(_ device: Device) {
        guard let browser, !connecting, pairedName == nil else { return }
        connecting = true
        invited = device.peer
        message = "Accept the request on \(device.name)."
        browser.invitePeer(device.peer, to: makeSession(), withContext: nil, timeout: 20)
        timeout = Task { [weak self] in
            try? await Task.sleep(for: .seconds(21))
            guard !Task.isCancelled, let self, self.connecting else { return }
            self.dropConnection()
            self.message = "The screen didn’t answer. Tap its name to try again."
        }
    }

    func reply(accept: Bool) {
        guard let invitation, let reply = invitationReply else { return }
        self.invitation = nil
        invitationReply = nil
        if accept {
            connecting = true
            invited = invitation.peer
            reply(true, makeSession())
        } else { reply(false, nil) }
    }

    func selectAsGameScreen(_ selected: Bool) {
        guard selectedForGame != selected else { return }
        selectedForGame = selected
        updateAvailability()
    }

    func startCasting() -> Bool {
        guard availableForGame, SportsRuntime.shared().startScreenCast({ pixel, timestamp in
            ScreenVideo.encode(pixel, at: timestamp)
        }) else { return false }
        castingMatch = true
        return true
    }

    func stopCasting() {
        guard castingMatch else { return }
        castingMatch = false
        SportsRuntime.shared().stopScreenCast()
        video.stopEncoding()
        send(Self.standby, reliable: true)
    }

    func disconnect() {
        let wasReceiving = receiving
        receiving = false
        invitationReply?(false, nil)
        invitationReply = nil
        invitation = nil
        advertiser?.stopAdvertisingPeer()
        advertiser = nil
        dropConnection()
        stopBrowsing()
        message = nil
        if wasReceiving {
            UIApplication.shared.isIdleTimerDisabled = previousIdleTimerSetting
            SportsDisplays.shared.phoneOrientationChanged()
        }
    }

    private func makeSession() -> MCSession {
        session?.disconnect()
        let session = MCSession(peer: peer, securityIdentity: nil, encryptionPreference: .required)
        session.delegate = delegate
        self.session = session
        return session
    }

    private func dropConnection() {
        let wasCasting = castingMatch
        stopCasting()
        timeout?.cancel()
        timeout = nil
        monitor?.cancel()
        monitor = nil
        let previous = session
        session = nil
        previous?.disconnect()
        invited = nil
        connecting = false
        let wasPaired = pairedName != nil
        pairedName = nil
        showingPicture = false
        video.resetDisplay()
        if wasPaired { updateAvailability() }
        if wasCasting, SportsSession.shared.active {
            SportsSession.shared.end()
            HubSession.shared.toast("Screen disconnected. Pair it again to start a new match.")
        }
    }

    private func updateAvailability() {
        let game = SportsSession.shared
        MultiplayerService.shared.setScreen(game.hasPlayScreen || SportsSession.benchmark)
    }

    fileprivate func found(_ peer: MCPeerID, on browser: MCNearbyServiceBrowser) {
        guard browser === self.browser, !discovered.contains(where: { $0.peer == peer }) else { return }
        discovered.append(Device(peer: peer))
        discovered.sort { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
    }

    fileprivate func lost(_ peer: MCPeerID, on browser: MCNearbyServiceBrowser) {
        guard browser === self.browser else { return }
        discovered.removeAll { $0.peer == peer }
    }

    fileprivate func offer(_ peer: MCPeerID, on advertiser: MCNearbyServiceAdvertiser,
                           reply: @escaping (Bool, MCSession?) -> Void) {
        guard advertiser === self.advertiser, invited == nil, invitation == nil else {
            reply(false, nil)
            return
        }
        invitation = Device(peer: peer)
        invitationReply = reply
    }

    fileprivate func failed(_ source: AnyObject) {
        guard source === browser || source === advertiser else { return }
        message = "Allow Local Network access for MotionSports in Settings, then try again."
    }

    fileprivate func changed(_ peer: MCPeerID, on session: MCSession, state: MCSessionState) {
        guard session === self.session, invited == peer else { return }
        switch state {
        case .connected:
            if receiving { finishPairing(with: peer); send(Self.ready, reliable: true) }
        case .notConnected:
            dropConnection()
            message = receiving ? nil : "Screen disconnected. Select a screen to reconnect."
            if !receiving { browse() }
        default: break
        }
    }

    private func finishPairing(with peer: MCPeerID) {
        pairedName = peer.displayName
        connecting = false
        timeout?.cancel()
        message = nil
        lastPacket = .now
        monitor?.cancel()
        monitor = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(for: .seconds(1))
                guard let self, !Task.isCancelled else { return }
                if self.lastPacket.duration(to: .now) > .seconds(6) {
                    self.dropConnection()
                    self.message = "The screen stopped responding. Pair it again."
                    if !self.receiving { self.browse() }
                    return
                }
                self.send(Self.ready, reliable: false)
            }
        }
        if !receiving { updateAvailability() }
    }

    fileprivate func packet(_ bytes: Data, from peer: MCPeerID, on session: MCSession) {
        guard session === self.session, invited == peer else { return }
        lastPacket = .now
        if bytes == Self.ready {
            if !receiving, pairedName == nil { finishPairing(with: peer) }
        } else if receiving, bytes == Self.standby {
            showingPicture = false
            video.resetDisplay()
        } else if !receiving, bytes.first == Self.frameAcknowledgment {
            var offset = 1
            if let sequence = bytes.readNetworkOrder(at: &offset) {
                video.acknowledge(sequence)
            }
        } else if receiving, pairedName != nil, bytes.first == 2 || bytes.first == 3 {
            if video.display(bytes) { showingPicture = true }
            var offset = 1
            if let sequence = bytes.readNetworkOrder(at: &offset) {
                var reply = Data([Self.frameAcknowledgment])
                reply.appendNetworkOrder(sequence)
                send(reply, reliable: true)
            }
        }
    }

    @discardableResult
    fileprivate func send(_ data: Data, reliable: Bool = false) -> Bool {
        guard let session, let invited, session.connectedPeers.contains(invited) else { return false }
        do {
            try session.send(data, toPeers: [invited], with: reliable ? .reliable : .unreliable)
            return true
        } catch { return false }
    }
}

// The framework callback can be answered asynchronously, after the player accepts.
private struct ScreenInvitation: @unchecked Sendable {
    let reply: (Bool, MCSession?) -> Void
}

private final class ScreenPeerDelegate: NSObject, MCNearbyServiceBrowserDelegate, MCNearbyServiceAdvertiserDelegate, MCSessionDelegate {
    func browser(_ browser: MCNearbyServiceBrowser, foundPeer peerID: MCPeerID, withDiscoveryInfo info: [String: String]?) {
        Task { @MainActor in NearbyPlayScreen.shared.found(peerID, on: browser) }
    }

    func browser(_ browser: MCNearbyServiceBrowser, lostPeer peerID: MCPeerID) {
        Task { @MainActor in NearbyPlayScreen.shared.lost(peerID, on: browser) }
    }

    func browser(_ browser: MCNearbyServiceBrowser, didNotStartBrowsingForPeers error: Error) {
        Task { @MainActor in NearbyPlayScreen.shared.failed(browser) }
    }

    func advertiser(_ advertiser: MCNearbyServiceAdvertiser, didNotStartAdvertisingPeer error: Error) {
        Task { @MainActor in NearbyPlayScreen.shared.failed(advertiser) }
    }

    func advertiser(_ advertiser: MCNearbyServiceAdvertiser, didReceiveInvitationFromPeer peerID: MCPeerID,
                    withContext context: Data?, invitationHandler: @escaping (Bool, MCSession?) -> Void) {
        let invitation = ScreenInvitation(reply: invitationHandler)
        Task { @MainActor in NearbyPlayScreen.shared.offer(peerID, on: advertiser, reply: invitation.reply) }
    }

    func session(_ session: MCSession, peer peerID: MCPeerID, didChange state: MCSessionState) {
        Task { @MainActor in NearbyPlayScreen.shared.changed(peerID, on: session, state: state) }
    }

    func session(_ session: MCSession, didReceive data: Data, fromPeer peerID: MCPeerID) {
        Task { @MainActor in NearbyPlayScreen.shared.packet(data, from: peerID, on: session) }
    }

    func session(_ session: MCSession, didReceive stream: InputStream, withName streamName: String, fromPeer peerID: MCPeerID) {}
    func session(_ session: MCSession, didStartReceivingResourceWithName name: String, fromPeer peerID: MCPeerID, with progress: Progress) {}
    func session(_ session: MCSession, didFinishReceivingResourceWithName name: String, fromPeer peerID: MCPeerID,
                 at localURL: URL?, withError error: Error?) {}
}

struct NearbyReceiverView: View {
    var nearby = NearbyPlayScreen.shared

    var body: some View {
        ZStack(alignment: .topLeading) {
            Color(hex: "09152E").ignoresSafeArea()
            if nearby.showingPicture {
                ScreenPicture(layer: nearby.layer).ignoresSafeArea()
            } else {
                PlayReceiverStandby(
                    title: nearby.pairedName.map { "Connected to \($0)" } ?? "Ready to be the screen",
                    detail: nearby.message ?? (nearby.pairedName == nil
                        ? "On the controller iPhone, choose this device."
                        : "Choose a sport and start the match on the controller iPhone.")
                )
            }
            Button { nearby.disconnect() } label: {
                Label("Exit screen", systemImage: "xmark").font(MotionBrand.font(.semiBold, 15))
                    .padding(.horizontal, 14).frame(minHeight: 44)
                    .foregroundStyle(.white)
                    .background(nearby.showingPicture ? .black.opacity(0.72) : MotionBrand.navyInk, in: Capsule())
            }
            .buttonStyle(.plain).padding(8)
        }
        .alert("Allow this iPhone to use your screen?", isPresented: Binding(
            get: { nearby.invitation != nil },
            set: { if !$0, nearby.invitation != nil { nearby.reply(accept: false) } }
        )) {
            Button("Connect") { nearby.reply(accept: true) }
            Button("Decline", role: .cancel) { nearby.reply(accept: false) }
        } message: { Text(nearby.invitation?.name ?? "") }
    }
}

private struct ScreenPicture: UIViewRepresentable {
    let layer: AVSampleBufferDisplayLayer
    func makeUIView(context: Context) -> ScreenView { ScreenView(picture: layer) }
    func updateUIView(_ uiView: ScreenView, context: Context) {}

    final class ScreenView: UIView {
        private let picture: AVSampleBufferDisplayLayer
        init(picture: AVSampleBufferDisplayLayer) {
            self.picture = picture
            super.init(frame: .zero)
            backgroundColor = .black
            picture.videoGravity = .resizeAspect
            layer.addSublayer(picture)
        }
        required init?(coder: NSCoder) { nil }
        override func layoutSubviews() {
            super.layoutSubviews()
            CATransaction.begin()
            CATransaction.setDisableActions(true)
            picture.frame = bounds
            CATransaction.commit()
        }
    }
}

@MainActor
private final class ScreenVideo {
    let layer = AVSampleBufferDisplayLayer()
    private var compression: VTCompressionSession?
    private var format: CMVideoFormatDescription?
    private var lastSequence: UInt32?
    private var encodeSequence: UInt32 = 0
    private var pending = Set<UInt32>()
    private var generation = UUID()

    nonisolated static func encode(_ pixel: CVPixelBuffer, at timestamp: TimeInterval) {
        // Metal completes on its render queue. The pixel buffer stays retained until encoding is submitted.
        let buffer = ScreenPixel(value: pixel)
        Task { @MainActor in
            let screen = NearbyPlayScreen.shared
            guard screen.castingMatch else { return }
            screen.video.encodeFrame(buffer.value, at: timestamp)
        }
    }

    private func encodeFrame(_ pixel: CVPixelBuffer, at timestamp: TimeInterval) {
        // Bound the sender queue even if a nearby screen or its Wi-Fi falls behind.
        guard pending.count < 4 else { return }
        if compression == nil {
            let result = VTCompressionSessionCreate(allocator: nil, width: Int32(CVPixelBufferGetWidth(pixel)),
                height: Int32(CVPixelBufferGetHeight(pixel)), codecType: kCMVideoCodecType_H264,
                encoderSpecification: nil, imageBufferAttributes: nil, compressedDataAllocator: nil,
                outputCallback: nil, refcon: nil, compressionSessionOut: &compression)
            guard result == noErr, let compression else { return }
            let settings: [String: Any] = [
                kVTCompressionPropertyKey_RealTime as String: true,
                kVTCompressionPropertyKey_AllowFrameReordering as String: false,
                kVTCompressionPropertyKey_AverageBitRate as String: 2_000_000,
                kVTCompressionPropertyKey_MaxKeyFrameInterval as String: 20,
                kVTCompressionPropertyKey_ExpectedFrameRate as String: 30,
                kVTCompressionPropertyKey_ProfileLevel as String: kVTProfileLevel_H264_Baseline_AutoLevel
            ]
            VTSessionSetProperties(compression, propertyDictionary: settings as CFDictionary)
            VTCompressionSessionPrepareToEncodeFrames(compression)
        }
        guard let compression else { return }
        let sequence = encodeSequence
        encodeSequence &+= 1
        pending.insert(sequence)
        let generation = generation
        let result = VTCompressionSessionEncodeFrame(compression, imageBuffer: pixel,
            presentationTimeStamp: CMTime(seconds: timestamp, preferredTimescale: 60_000),
            duration: .invalid, frameProperties: nil, infoFlagsOut: nil) { status, _, sample in
            let packet = status == noErr ? sample.flatMap { Self.pack($0, sequence: sequence) } : nil
            Task { @MainActor in
                let screen = NearbyPlayScreen.shared
                guard screen.castingMatch, screen.video.generation == generation else { return }
                if let packet, screen.send(packet, reliable: true) { return }
                screen.video.acknowledge(sequence)
            }
        }
        if result != noErr { acknowledge(sequence) }
    }

    func acknowledge(_ sequence: UInt32) { pending.remove(sequence) }

    func stopEncoding() {
        generation = UUID()
        if let compression { VTCompressionSessionInvalidate(compression) }
        compression = nil
        encodeSequence = 0
        pending.removeAll()
    }

    func resetDisplay() {
        layer.sampleBufferRenderer.flush(removingDisplayedImage: true)
        format = nil
        lastSequence = nil
    }

    /// Type, sequence, SPS and PPS (keyframes), then the original length-prefixed NAL units.
    nonisolated private static func pack(_ sample: CMSampleBuffer, sequence: UInt32) -> Data? {
        guard let block = CMSampleBufferGetDataBuffer(sample), let description = CMSampleBufferGetFormatDescription(sample) else { return nil }
        let attachments = CMSampleBufferGetSampleAttachmentsArray(sample, createIfNecessary: false) as? [[String: Any]]
        let keyframe = (attachments?.first?[kCMSampleAttachmentKey_NotSync as String] as? Bool) != true
        var packet = Data([keyframe ? 2 : 3])
        packet.appendNetworkOrder(sequence)
        if keyframe {
            for index in 0..<2 {
                var set: UnsafePointer<UInt8>?
                var size = 0
                guard CMVideoFormatDescriptionGetH264ParameterSetAtIndex(description, parameterSetIndex: index,
                    parameterSetPointerOut: &set, parameterSetSizeOut: &size, parameterSetCountOut: nil,
                    nalUnitHeaderLengthOut: nil) == noErr, let set else { return nil }
                packet.appendNetworkOrder(UInt32(size))
                packet.append(set, count: size)
            }
        }
        let size = CMBlockBufferGetDataLength(block)
        let offset = packet.count
        packet.count += size
        let copied = packet.withUnsafeMutableBytes { bytes in
            guard let base = bytes.baseAddress else { return kCMBlockBufferBadPointerParameterErr }
            return CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: size, destination: base.advanced(by: offset))
        }
        return copied == noErr ? packet : nil
    }

    func display(_ packet: Data) -> Bool {
        guard packet.count <= 500_000, let kind = packet.first, kind == 2 || kind == 3 else { return false }
        var offset = 1
        guard let sequence = packet.readNetworkOrder(at: &offset) else { return false }
        if let lastSequence, sequence <= lastSequence { return false }
        if kind == 2 {
            guard let sps = packet.readPart(at: &offset), let pps = packet.readPart(at: &offset) else { return false }
            format = sps.withUnsafeBufferPointer { spsBuffer in
                pps.withUnsafeBufferPointer { ppsBuffer in
                    guard let sps = spsBuffer.baseAddress, let pps = ppsBuffer.baseAddress else { return nil }
                    var output: CMFormatDescription?
                    let status = CMVideoFormatDescriptionCreateFromH264ParameterSets(allocator: nil, parameterSetCount: 2,
                        parameterSetPointers: [sps, pps], parameterSetSizes: [spsBuffer.count, ppsBuffer.count],
                        nalUnitHeaderLength: 4, formatDescriptionOut: &output)
                    return status == noErr ? output : nil
                }
            }
        } else if lastSequence.map({ sequence != $0 &+ 1 }) ?? true {
            return false
        }
        guard let format, packet.count > offset, let sample = Self.sample(packet.dropFirst(offset), format: format) else { return false }
        let renderer = layer.sampleBufferRenderer
        if renderer.requiresFlushToResumeDecoding {
            renderer.flush()
            guard kind == 2 else { return false }
        }
        renderer.enqueue(sample)
        lastSequence = sequence
        return true
    }

    private static func sample(_ bytes: Data, format: CMVideoFormatDescription) -> CMSampleBuffer? {
        var memory: CMBlockBuffer?
        let size = bytes.count
        guard CMBlockBufferCreateWithMemoryBlock(allocator: nil, memoryBlock: nil, blockLength: size, blockAllocator: nil,
            customBlockSource: nil, offsetToData: 0, dataLength: size, flags: 0, blockBufferOut: &memory) == noErr,
            let memory else { return nil }
        let written = bytes.withUnsafeBytes { buffer in
            guard let address = buffer.baseAddress else { return kCMBlockBufferBadPointerParameterErr }
            return CMBlockBufferReplaceDataBytes(with: address, blockBuffer: memory, offsetIntoDestination: 0, dataLength: size)
        }
        guard written == noErr else { return nil }
        var timing = CMSampleTimingInfo(duration: .invalid, presentationTimeStamp: .zero, decodeTimeStamp: .invalid)
        var sample: CMSampleBuffer?
        guard CMSampleBufferCreateReady(allocator: nil, dataBuffer: memory, formatDescription: format, sampleCount: 1,
            sampleTimingEntryCount: 1, sampleTimingArray: &timing, sampleSizeEntryCount: 1, sampleSizeArray: [size],
            sampleBufferOut: &sample) == noErr, let sample,
            let attachments = CMSampleBufferGetSampleAttachmentsArray(sample, createIfNecessary: true) else { return nil }
        let attachment = unsafeBitCast(CFArrayGetValueAtIndex(attachments, 0), to: CFMutableDictionary.self)
        CFDictionarySetValue(attachment, Unmanaged.passUnretained(kCMSampleAttachmentKey_DisplayImmediately).toOpaque(),
                             Unmanaged.passUnretained(kCFBooleanTrue).toOpaque())
        return sample
    }
}

private struct ScreenPixel: @unchecked Sendable {
    let value: CVPixelBuffer
}

private extension Data {
    mutating func appendNetworkOrder(_ value: UInt32) {
        var value = value.bigEndian
        Swift.withUnsafeBytes(of: &value) { append(contentsOf: $0) }
    }

    func readNetworkOrder(at offset: inout Int) -> UInt32? {
        guard count - offset >= 4 else { return nil }
        let start = index(startIndex, offsetBy: offset)
        let value = self[start..<index(start, offsetBy: 4)].reduce(UInt32(0)) { ($0 << 8) | UInt32($1) }
        offset += 4
        return value
    }

    func readPart(at offset: inout Int) -> [UInt8]? {
        guard let length = readNetworkOrder(at: &offset), length > 0, length <= count - offset else { return nil }
        defer { offset += Int(length) }
        return Array(dropFirst(offset).prefix(Int(length)))
    }
}
