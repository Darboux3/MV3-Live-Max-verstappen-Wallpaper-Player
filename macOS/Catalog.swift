import AppKit
import ImageIO

enum Theme: String, CaseIterable, Codable, Hashable {
    case day, night, suzuka, studio, rb22

    var title: String {
        switch self {
        case .day:    return "银蓝晨光"
        case .night:  return "午夜蓝调"
        case .suzuka: return "铃鹿春日"
        case .studio: return "展厅掠影"
        case .rb22:   return "红胎风洞"
        }
    }
    var index: Int { Theme.allCases.firstIndex(of:self)! }
    var movie: URL? { Bundle.main.url(forResource:rawValue,withExtension:"mp4",subdirectory:"Wallpapers") }
    var still: URL? { Bundle.main.url(forResource:rawValue,withExtension:"jpg",subdirectory:"Covers") }
    func cover(maxPixels: Int = 2560) -> CGImage? {
        guard let url=still, let source=CGImageSourceCreateWithURL(url as CFURL,nil) else{return nil}
        let opts=[kCGImageSourceCreateThumbnailFromImageAlways:true,
                  kCGImageSourceThumbnailMaxPixelSize:maxPixels,
                  kCGImageSourceShouldCacheImmediately:true] as CFDictionary
        return CGImageSourceCreateThumbnailAtIndex(source,0,opts)
    }
    var menuImage: NSImage? {
        guard let cg=cover(maxPixels:152) else{return nil}
        let sz=NSSize(width:60,height:39)
        return NSImage(size:sz,flipped:false){ rect in
            NSGraphicsContext.saveGraphicsState()
            defer {NSGraphicsContext.restoreGraphicsState()}
            NSBezierPath(roundedRect:rect,xRadius:6.5,yRadius:6.5).addClip()
            NSImage(cgImage:cg,size:sz).draw(in:rect,from:.zero,operation:.copy,fraction:1.0)
            let outline=NSBezierPath(roundedRect:rect.insetBy(dx:0.25,dy:0.25),xRadius:6.25,yRadius:6.25)
            outline.lineWidth=0.5
            NSColor.white.withAlphaComponent(0.19).setStroke()
            outline.stroke()
            return true
        }
    }
    static func next(after value:Theme, among entries:Set<Theme>) -> Theme {
        let all=allCases
        for step in 1...all.count {
            let candidate=all[(value.index+step)%all.count]
            if entries.contains(candidate){return candidate}
        }
        return value
    }
}

enum Delay: Int, CaseIterable, Codable {
    case clip=0, minute=60, five=300, fifteen=900, thirty=1800, hour=3600
    var text: String {
        switch self {
        case .clip: return "每段播完切换"
        case .hour: return "每小时"
        default: return "每 \(rawValue/60) 分钟"
        }
    }
}

struct Options: Codable, Equatable {
    var selection: Theme = .day
    var cycling = true
    var delay: Delay = .clip
    var included = Set(Theme.allCases)
    var halfTime = false
    var lowPowerPause = true
    var speed: Float { halfTime ? 0.5 : 1.0 }
    mutating func repair(){
        if included.count<2 { included=Set(Theme.allCases) }
        if cycling && !included.contains(selection) {selection=Theme.next(after:selection,among:included)}
    }
    mutating func next(){
        selection=Theme.next(after:selection,among:cycling ? included : Set(Theme.allCases))
    }
}

final class Store {
    private let defaults: UserDefaults?
    private var memory:Data?
    private let key="WallpapersV2"
    init(defaults:UserDefaults?){self.defaults=defaults}
    func save(_ value:Options){
        guard let data=try? JSONEncoder().encode(value) else{return}
        if let settings=defaults {settings.set(data,forKey:key)}
        else {memory=data}
    }
    func retrieve()->Options {
        guard let data=defaults?.data(forKey:key) ?? memory,
              var prefs=try? JSONDecoder().decode(Options.self,from:data) else{return Options()}
        prefs.repair()
        return prefs
    }
}

// A one-shot timer accounts only for running time. End-of-clip mode needs no timer.
final class ActiveClock {
    private var timer:Timer?
    private var startedAt:TimeInterval?
    private(set) var remaining:TimeInterval=0
    private var uptime:TimeInterval {ProcessInfo.processInfo.systemUptime}
    var active:Bool { timer?.isValid==true }
    var left:TimeInterval { max(0,remaining-(startedAt.map{uptime-$0} ?? 0)) }
    var onFire:(()->Void)?
    func reset(to seconds:TimeInterval=0){
        suspend()
        remaining=seconds
    }
    func suspend(){
        if timer != nil {remaining=left}
        timer?.invalidate()
        timer=nil
        startedAt=nil
    }
    func resume(){
        guard timer==nil else{return}
        startedAt=uptime
        let next=Timer(timeInterval:max(0.03,remaining),repeats:false){[weak self] _ in
            guard let self else{return}
            self.startedAt=nil
            self.timer=nil
            self.remaining=0
            self.onFire?()
        }
        next.tolerance=min(0.32,0.005*remaining)
        timer=next
        RunLoop.main.add(next,forMode:.common)
    }
    deinit { timer?.invalidate() }
}
