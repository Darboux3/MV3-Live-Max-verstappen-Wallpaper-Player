import Foundation
import AppKit

final class Controller {
    let stage:Stage
    let store:Store
    let clock=ActiveClock()
    private(set) var prefs:Options
    private(set) var paused=false
    private(set) var hidden=false
    private var asleep=false, inactive=false, lowPower=false, screenOK=true
    private var started=false
    private var lastSaved:Options?
    var changed:(()->Void)?
    var playFailed:((Theme)->Void)?
    var themeChanged:((Theme)->Void)?
    var visible:Bool { !hidden && !asleep && !inactive && screenOK }
    var powerHold:Bool { lowPower && prefs.lowPowerPause }
    var running:Bool { visible && !paused && !powerHold }
    var isTimed:Bool {prefs.cycling && prefs.delay != .clip}
    var summary:String {
        if hidden{return "已隐藏"}
        if paused{return "已暂停"}
        if powerHold{return "低电量暂停"}
        return prefs.cycling ? "自动轮播" : "单张循环"
    }
    var speedLabel:String {prefs.halfTime ? "48 秒" : "24 秒"}
    init(screen:NSScreen,testing:Bool,store:Store) {
        self.store=store
        prefs=store.retrieve()
        stage=Stage(screen:screen,offscreen:testing)
        lowPower=testing ? false : ProcessInfo.processInfo.isLowPowerModeEnabled
        stage.onEnd={ [weak self] in
            guard let self,self.running,self.prefs.cycling,self.prefs.delay == .clip else{return}
            self.advance()
        }
        clock.onFire={ [weak self] in
            guard let self,self.running,self.isTimed else{return}
            self.advance()
        }
    }
    func begin(){
        started=true
        apply(reset:true,save:false)
    }
    private func save(){
        if lastSaved != prefs {store.save(prefs);lastSaved=prefs}
    }
    private func apply(reset:Bool=false,save shouldSave:Bool=false) {
        guard started else{return}
        prefs.repair()
        let old=stage.playing?.theme
        let switching=old != prefs.selection
        if switching {
            guard stage.choose(prefs.selection,animated:visible) else{
                let bad=prefs.selection
                if let old {prefs.selection=old}
                prefs.cycling=false
                clock.suspend()
                playFailed?(bad)
                return
            }
        }
        stage.update(show:visible,rate:running ? prefs.speed : 0)
        if reset || switching {clock.reset(to:TimeInterval(prefs.delay.rawValue))}
        if isTimed && running {clock.resume()} else {clock.suspend()}
        if shouldSave {save()}
        if switching {themeChanged?(prefs.selection)}
        changed?()
    }
    func setFixed(_ theme:Theme){
        prefs.cycling=false
        prefs.selection=theme
        hidden=false
        apply(reset:true,save:true)
    }
    func toggleAutomatic(){
        prefs.cycling.toggle()
        hidden=false
        apply(reset:true,save:true)
    }
    func setDelay(_ delay:Delay){
        prefs.delay=delay
        prefs.cycling=true
        hidden=false
        apply(reset:true,save:true)
    }
    func editPlaylist(_ theme:Theme){
        if prefs.included.contains(theme) {
            guard prefs.included.count>2 else{return}
            prefs.included.remove(theme)
        } else {
            prefs.included.insert(theme)
        }
        apply(save:true)
    }
    func includeAll(){
        prefs.included=Set(Theme.allCases)
        apply(save:true)
    }
    func advance(manual:Bool=false){
        if manual {hidden=false}
        prefs.next()
        apply(reset:true,save:manual)
    }
    func togglePause(){
        paused.toggle()
        if !paused {hidden=false}
        apply()
    }
    func toggleHidden(){hidden.toggle();apply()}
    func reappear(){hidden=false;apply()}
    func toggleSpeed(){prefs.halfTime.toggle();apply(save:true)}
    func toggleEnergy(){prefs.lowPowerPause.toggle();apply(save:true)}
    func setLowPower(_ value:Bool){lowPower=value;apply()}
    func sleep(_ value:Bool){asleep=value;apply()}
    func sessionInactive(_ value:Bool){inactive=value;apply()}
    func fitDisplay(){
        let screen=singleDisplay()
        screenOK=screen != nil
        if let screen {stage.fit(screen)}
        apply()
    }
    func shutDown(){
        guard started else{return}
        started=false
        save()
        clock.reset()
        stage.end()
    }
}
