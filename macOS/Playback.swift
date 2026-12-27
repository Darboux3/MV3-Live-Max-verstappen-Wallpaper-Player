import AppKit
import AVFoundation
import QuartzCore
import CoreGraphics

func singleDisplay()->NSScreen? {
    NSScreen.screens.first { screen in
        guard let n=screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber else{return false}
        return CGDisplayIsBuiltin(CGDirectDisplayID(n.uint32Value)) != 0
    } ?? NSScreen.screens.first
}

final class BackgroundWindow:NSWindow {
    override var canBecomeKey:Bool {false}
    override var canBecomeMain:Bool {false}
    override func constrainFrameRect(_ frameRect:NSRect,to screen:NSScreen?)->NSRect {frameRect}
}

func noAnimation(_ changes:()->Void){
    CATransaction.begin()
    CATransaction.setDisableActions(true)
    changes()
    CATransaction.commit()
}

// Covers the very first decoded frame and lets a different wallpaper be selected while paused.
final class Clip {
    let theme:Theme
    let root=CALayer()
    let video:AVPlayerLayer
    let queue=AVQueuePlayer()
    let looper:AVPlayerLooper
    private var ready:NSKeyValueObservation?
    private var token:NSObjectProtocol?
    var onCompleted:(()->Void)?
    private var shutDown=false
    private(set) var endCount=0
    init?(_ theme:Theme,bounds:CGRect) {
        guard let url=theme.movie,let poster=theme.cover() else {return nil}
        self.theme=theme
        queue.volume=0
        queue.isMuted=true
        queue.preventsDisplaySleepDuringVideoPlayback=false
        queue.actionAtItemEnd = .advance
        queue.automaticallyWaitsToMinimizeStalling=false
        queue.allowsExternalPlayback=false
        looper=AVPlayerLooper(player:queue,templateItem:AVPlayerItem(url:url))
        video=AVPlayerLayer(player:queue)
        noAnimation {
            root.frame=bounds
            root.contentsGravity = .resizeAspectFill
            root.masksToBounds=true
            root.contents=poster
            root.backgroundColor=NSColor.black.cgColor
            root.autoresizingMask=[.layerWidthSizable,.layerHeightSizable]
            video.frame=root.bounds
            video.videoGravity = .resizeAspectFill
            video.autoresizingMask=[.layerWidthSizable,.layerHeightSizable]
            video.opacity=0
            root.addSublayer(video)
        }
        ready=video.observe(\.isReadyForDisplay,options:[.initial,.new]){[weak self] layer,_ in
            guard layer.isReadyForDisplay else{return}
            DispatchQueue.main.async { [weak self] in
                guard let self,!self.shutDown,self.video.isReadyForDisplay else{return}
                noAnimation {
                    self.video.opacity=1
                    self.root.contents=nil
                }
                self.ready=nil
            }
        }
        token=NotificationCenter.default.addObserver(forName:.AVPlayerItemDidPlayToEndTime,object:nil,queue:.main){
            [weak self] note in
            guard let self, !self.shutDown, let item=note.object as? AVPlayerItem,
                  let asset=item.asset as? AVURLAsset,asset.url==url else{return}
            self.endCount+=1
            // Let the queue finish promoting its replica before changing players.
            DispatchQueue.main.async{ [weak self] in self?.onCompleted?() }
        }
    }
    func changeRate(_ rate:Float){
        guard !shutDown else{return}
        if rate<=0 { queue.pause();return }
        if queue.defaultRate != rate {queue.defaultRate=rate}
        if queue.rate != rate {queue.playImmediately(atRate:rate)}
    }
    func dispose(){
        guard !shutDown else {return}
        shutDown=true
        onCompleted=nil
        if let token {NotificationCenter.default.removeObserver(token)}
        token=nil
        ready?.invalidate()
        ready=nil
        queue.pause()
        looper.disableLooping()
        video.player=nil
        queue.removeAllItems()
        noAnimation {
            root.removeAllAnimations()
            root.removeFromSuperlayer()
            root.contents=nil
        }
    }
    deinit { dispose() }
}

// The old movie only lives for the crossfade. At rest there is exactly one player.
final class Stage {
    static let level=Int(CGWindowLevelForKey(.desktopWindow))+1
    let window:BackgroundWindow
    private let container=NSView(frame:.zero)
    let offscreen:Bool
    private(set) var playing:Clip?
    private(set) var outgoing:Clip?
    private var releaseJob:DispatchWorkItem?
    var onEnd:(()->Void)?
    var liveLayerCount:Int {container.layer?.sublayers?.count ?? 0}
    init(screen:NSScreen,offscreen:Bool){
        self.offscreen=offscreen
        window=BackgroundWindow(contentRect:screen.frame,styleMask:.borderless,backing:.buffered,defer:false)
        window.title="MV3 Live"
        window.hasShadow=false
        window.isOpaque=true
        window.backgroundColor = .black
        window.ignoresMouseEvents=true
        window.isReleasedWhenClosed=false
        window.isExcludedFromWindowsMenu=true
        window.isRestorable=false
        window.hidesOnDeactivate=false
        window.collectionBehavior=[.canJoinAllSpaces,.stationary,.ignoresCycle]
        window.animationBehavior = .none
        window.level=NSWindow.Level(rawValue:Self.level)
        container.frame=CGRect(origin:.zero,size:screen.frame.size)
        container.wantsLayer=true
        container.layer?.backgroundColor=NSColor.black.cgColor
        window.contentView=container
        fit(screen)
    }
    func fit(_ screen:NSScreen){
        noAnimation {
            window.setFrame(screen.frame,display:true)
            for clip in [playing,outgoing].compactMap({$0}){
                clip.root.frame=container.bounds
                clip.video.frame=container.bounds
            }
        }
    }
    private func clearOut(){
        releaseJob?.cancel()
        releaseJob=nil
        outgoing?.dispose()
        outgoing=nil
    }
    @discardableResult func choose(_ item:Theme, animated:Bool)->Bool{
        if item==playing?.theme{return true}
        guard let next=Clip(item,bounds:container.bounds) else{return false}
        next.onCompleted={ [weak self,weak next] in
            guard let self,let next,self.playing === next else{return}
            self.onEnd?()
        }
        clearOut()
        let previous=playing
        previous?.onCompleted=nil
        previous?.changeRate(0)
        playing=next
        noAnimation {container.layer?.addSublayer(next.root)}
        guard let old=previous else{return true}
        if animated && !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion {
            outgoing=old
            let fade=CABasicAnimation(keyPath:"opacity")
            fade.fromValue=0
            fade.toValue=1
            fade.duration=0.86
            fade.timingFunction=CAMediaTimingFunction(name:.easeInEaseOut)
            next.root.add(fade,forKey:"transition")
            let remove=DispatchWorkItem{[weak self,weak old] in
                guard let self,let old,self.outgoing===old else{return}
                self.clearOut()
            }
            releaseJob=remove
            DispatchQueue.main.asyncAfter(deadline:.now()+0.94,execute:remove)
        } else {old.dispose()}
        return true
    }
    func update(show:Bool,rate:Float) {
        if show {
            if !offscreen && !window.isVisible {window.orderFrontRegardless()}
            playing?.changeRate(rate)
        } else {
            playing?.changeRate(0)
            clearOut()
            window.orderOut(nil)
        }
    }
    func end(){
        clearOut()
        onEnd=nil
        playing?.dispose()
        playing=nil
        window.orderOut(nil)
        window.close()
    }
}
