import Foundation
import AVFoundation
import AppKit

private func verify(_ ok:Bool,_ message:String){
    print(ok ? "PASS" : "FAIL",message)
    fflush(stdout)
    if !ok{exit(2)}
}
private func tick(_ seconds:TimeInterval){
    let deadline=Date(timeIntervalSinceNow:seconds)
    while Date()<deadline{
        autoreleasepool{RunLoop.main.run(until:min(deadline,Date(timeIntervalSinceNow:0.032)))}
    }
}
private func until(_ timeout:TimeInterval,_ ok:()->Bool)->Bool{
    let start=Date()
    while !ok() && Date().timeIntervalSince(start)<timeout{ tick(0.035) }
    return ok()
}
private func validMovie(_ url:URL)->Bool {
    var result:Bool?
    Task { @MainActor in
        do {
            let movie=AVURLAsset(url:url)
            let duration=try await movie.load(.duration)
            let videos=try await movie.loadTracks(withMediaType:.video)
            let audio=try await movie.loadTracks(withMediaType:.audio)
            guard let video=videos.first else {result=false;return}
            let (size,fps)=try await video.load(.naturalSize,.nominalFrameRate)
            result=abs(duration.seconds-24)<0.001 && size==CGSize(width:2560,height:1664)
                && fps==30 && audio.isEmpty && videos.count==1
        } catch {
            print("Movie validation:",error)
            result=false
        }
    }
    return until(5){result != nil} && result==true
}
private func selectMenuItem(_ item:NSMenuItem){
    guard let menu=item.menu,item.isEnabled else{verify(false,"disabled command "+item.title);return}
    let old=item.title
    let index=menu.index(of:item)
    if index<0{verify(false,"missing item "+old);return}
    autoreleasepool{ menu.performActionForItem(at:index) }
}
private func testLoop(_ c:Controller){
    let initial=ProcessInfo.processInfo.systemUptime
    var events:[Theme]=[]
    var durations:[Double]=[]
    var previous=initial
    c.themeChanged={theme in
        let now=ProcessInfo.processInfo.systemUptime
        let length=now-previous
        durations.append(length)
        previous=now
        events.append(theme)
        print(String(format:"switch %02d %.3f",events.count,length),theme.rawValue)
        fflush(stdout)
    }
    c.begin()
    let finished=until(130){ events.count==6 }
    verify(finished && events==[.day,.night,.suzuka,.studio,.rb22,.day],"five full clips, ordered wrap to first")
    verify(durations.dropFirst().allSatisfy({abs($0-24)<0.9}),"normal-speed clip timing")
    tick(1.3)
    verify(c.stage.liveLayerCount==1 && c.stage.outgoing==nil,"crossfade teardown")
    c.shutDown()
}
private final class WeakBox {
    weak var clip:Clip?
    init(_ clip:Clip?){self.clip=clip}
}
func runChecks(){
    guard let display=singleDisplay() else{print("No screen");exit(2)}
    let storage=Store(defaults:nil)
    let c=Controller(screen:display,testing:true,store:storage)
    if CommandLine.arguments.contains("--natural-loop"){testLoop(c);return}
    let ui=Controls(manager:c,install:false)
    c.begin()
    let stage=c.stage
    let win=stage.window
    verify(!win.isVisible && !win.canBecomeKey && win.ignoresMouseEvents && win.frame==display.frame,"hidden full-screen, click-through and non-key")
    verify(win.level.rawValue>Int(CGWindowLevelForKey(.desktopWindow)) && win.level.rawValue<Int(CGWindowLevelForKey(.desktopIconWindow)),"between system wallpaper and Finder icons")
    verify(ui.fixedRows.count==5 && ui.fixedRows.allSatisfy({$0.image != nil && $0.image?.size.width == 60}),"five title and thumbnail rows")
    verify(c.prefs.selection == .day && ui.automatic.state == .on,"defaults to cycling")
    var oldClips=[WeakBox]()
    func ready(_ theme:Theme)->Bool{
        until(3.5) {
            guard let clip=stage.playing else{return false}
            return clip.theme==theme && clip.queue.status == .readyToPlay && clip.looper.status == .ready && clip.queue.currentTime().seconds>0.115 && clip.queue.rate>0
        }
    }
    func jumpToEnd(){
        guard let clip=stage.playing else{return}
        clip.queue.seek(to:CMTime(value:23700,timescale:1000),toleranceBefore:.zero,toleranceAfter:.zero)
        clip.changeRate(c.prefs.speed)
    }
    for theme in Theme.allCases {
        verify(ready(theme),theme.rawValue+" starts in order")
        guard let slot=stage.playing,let url=theme.movie else{exit(2)}
        verify(validMovie(url),theme.rawValue+" 2560x1664 30 fps, 24s silent")
        print("display",theme.rawValue,slot.video.isReadyForDisplay,"framesize",slot.video.frame,"status",slot.queue.status.rawValue)
        verify(slot.queue.isMuted && !slot.queue.preventsDisplaySleepDuringVideoPlayback,theme.rawValue+" silent and display sleep permitted")
        oldClips.append(WeakBox(slot))
        jumpToEnd()
        verify(until(2.1){ c.prefs.selection != theme },theme.rawValue+" end-of-clip event advances")
    }
    tick(1.2)
    verify(c.prefs.selection == .day && stage.outgoing==nil && stage.liveLayerCount==1,"wrap and retire old layers")
    verify(oldClips.allSatisfy({$0.clip==nil}),"all inactive clip objects released")
    for theme in Theme.allCases.reversed(){
        selectMenuItem(ui.fixedRows[theme.index])
        verify(!c.prefs.cycling && c.prefs.selection==theme && ui.fixedRows[theme.index].state == .on && ui.automatic.state == .off && ready(theme),theme.rawValue+" manual pin")
        let chosen=stage.playing
        jumpToEnd()
        verify(until(2){chosen?.looper.loopCount ?? 0 > 0} && stage.playing===chosen && c.prefs.selection==theme,theme.rawValue+" repeats while pinned")
    }
    selectMenuItem(ui.speed)
    verify(until(1.2){stage.playing?.queue.rate == 0.5},"half playback speed")
    jumpToEnd()
    let n=stage.playing?.looper.loopCount ?? 0
    verify(until(2.3){(stage.playing?.looper.loopCount ?? 0)>n} && stage.playing?.queue.rate==0.5,"half speed after looping")
    selectMenuItem(ui.pause)
    tick(0.05)
    let held=stage.playing!.queue.currentTime().seconds
    tick(0.22)
    verify(c.paused && abs(stage.playing!.queue.currentTime().seconds-held)<0.026,"pause holds frame")
    selectMenuItem(ui.fixedRows[2])
    verify(c.paused && stage.playing?.theme == .suzuka && stage.playing?.queue.rate==0,"switching in paused mode shows the chosen cover")
    selectMenuItem(ui.pause)
    selectMenuItem(ui.speed)
    verify(ready(.suzuka) && stage.playing?.queue.rate == 1,"continue selected scene")
    selectMenuItem(ui.automatic)
    verify(c.prefs.cycling && c.prefs.selection == .suzuka,"automatic mode resumes from selected theme")
    selectMenuItem(ui.includedRows[3])
    selectMenuItem(ui.next)
    verify(c.prefs.selection == .rb22 && c.prefs.cycling,"next skips excluded scenes")
    selectMenuItem(ui.includedRows[0])
    selectMenuItem(ui.includedRows[1])
    verify(c.prefs.included.count==2 && !ui.includedRows[2].isEnabled,"playlist always has at least two in rotation")
    selectMenuItem(ui.all)
    verify(c.prefs.included.count==5,"restore whole playlist")
    for item in ui.delayRows.dropFirst(){
        selectMenuItem(item)
        verify(c.clock.active && abs(c.clock.left-Double(item.tag))<0.3,"interval "+String(item.tag))
    }
    c.clock.reset(to:0.75)
    c.clock.resume()
    tick(0.16)
    selectMenuItem(ui.pause)
    let remain=c.clock.left
    tick(0.26)
    verify(!c.clock.active && abs(remain-c.clock.left)<0.01,"timed countdown stays frozen during pause")
    selectMenuItem(ui.pause)
    verify(until(1.4){c.prefs.selection == .day},"timed rotation fires once after remaining active time")
    c.setLowPower(true)
    verify(!c.running && !c.clock.active && stage.playing?.queue.rate==0,"low power suspends both movie and rotation")
    selectMenuItem(ui.energy)
    verify(c.running && c.clock.active,"low power opt-out")
    c.setLowPower(false)
    selectMenuItem(ui.energy)
    selectMenuItem(ui.hide)
    verify(c.hidden && !c.running && !c.clock.active,"hide freezes playback")
    selectMenuItem(ui.hide)
    c.sleep(true);c.sessionInactive(true);c.sleep(false)
    verify(!c.running && !c.clock.active,"inactive user session cannot resume early")
    c.sessionInactive(false)
    verify(c.running && c.clock.active,"screen wake resumes playback and countdown")
    selectMenuItem(ui.delayRows[0])
    verify(c.prefs.delay == .clip && !c.clock.active,"end-of-clip mode removes timer")
    for i in 0..<14 {
        oldClips.append(WeakBox(stage.playing))
        selectMenuItem(ui.fixedRows[i%5])
        verify(stage.liveLayerCount<=2,"rapid switch "+String(i+1))
    }
    tick(1.2)
    verify(oldClips.allSatisfy({$0.clip==nil}) && stage.liveLayerCount==1,"rapid switches release all previous players")
    verify(!win.isVisible,"test never appeared on the desktop")
    let expected=c.prefs
    c.shutDown()
    verify(stage.liveLayerCount==0,"stop releases the visible player")
    let second=Controller(screen:display,testing:true,store:storage)
    second.begin()
    verify(second.prefs==expected && !second.prefs.cycling && second.stage.playing?.theme==expected.selection,"selection and mode restored on launch")
    second.shutDown()
    let asleepController=Controller(screen:display,testing:true,store:Store(defaults:nil))
    asleepController.sleep(true)
    asleepController.begin()
    tick(0.25)
    verify(!asleepController.running && !asleepController.clock.active && asleepController.stage.playing?.queue.rate==0 && !asleepController.stage.window.isVisible,"start during display sleep stays paused")
    asleepController.sleep(false)
    verify(until(2){(asleepController.stage.playing?.queue.currentTime().seconds ?? 0)>0.12} && asleepController.running,"wake starts display-sleep launch")
    asleepController.shutDown()
    print("ALL CHECKS PASSED")
}
