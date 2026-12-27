import AppKit
import Foundation
import AVFoundation

final class LiveApp:NSObject,NSApplicationDelegate {
    private var manager:Controller?
    private var controls:Controls?
    private var watchers:[(NotificationCenter,NSObjectProtocol)]=[]
    private func watch(_ center:NotificationCenter,_ event:Notification.Name,_ action:@escaping (Controller)->Void) {
        let token=center.addObserver(forName:event,object:nil,queue:.main){[weak self] _ in
            if let controller=self?.manager {action(controller)}
        }
        watchers.append((center,token))
    }
    private func fail(_ message:String) {
        let warning=NSAlert()
        warning.messageText="无法播放这张动态墙纸"
        warning.informativeText=message
        warning.runModal()
    }
    func applicationDidFinishLaunching(_ note:Notification){
        guard let screen=singleDisplay(),Stage.level<Int(CGWindowLevelForKey(.desktopIconWindow)) else{
            fail("请接入显示器后再打开 MV3 Live。")
            NSApp.terminate(nil)
            return
        }
        guard Theme.allCases.allSatisfy({$0.movie != nil && $0.still != nil}) else{
            fail("应用中缺少墙纸资源。请使用压缩包内的完整应用。")
            NSApp.terminate(nil)
            return
        }
        let listener=Controller(screen:screen,testing:false,store:Store(defaults:.standard))
        listener.playFailed={ [weak self] theme in self?.fail("请检查应用内的「"+theme.title+"」文件。") }
        manager=listener
        controls=Controls(manager:listener,install:true)
        let space=NSWorkspace.shared.notificationCenter
        watch(space,NSWorkspace.screensDidSleepNotification){$0.sleep(true)}
        watch(space,NSWorkspace.screensDidWakeNotification){$0.fitDisplay();$0.sleep(false)}
        watch(space,NSWorkspace.sessionDidResignActiveNotification){$0.sessionInactive(true)}
        watch(space,NSWorkspace.sessionDidBecomeActiveNotification){$0.fitDisplay();$0.sessionInactive(false)}
        watch(.default,NSApplication.didChangeScreenParametersNotification){$0.fitDisplay()}
        watch(.default,.NSProcessInfoPowerStateDidChange){$0.setLowPower(ProcessInfo.processInfo.isLowPowerModeEnabled)}
        // A launch can happen during display sleep, before any sleep notification is sent.
        listener.sleep(CGDisplayIsAsleep(CGMainDisplayID()) != 0)
        listener.begin()
    }
    func applicationShouldHandleReopen(_ app:NSApplication,hasVisibleWindows flag:Bool)->Bool{
        manager?.reappear()
        controls?.present()
        return false
    }
    func applicationWillTerminate(_ note:Notification){
        for (center,observer) in watchers{center.removeObserver(observer)}
        controls?.remove()
        manager?.shutDown()
    }
}

let testing=CommandLine.arguments.contains("--self-test")
let app=NSApplication.shared
if testing {
    app.setActivationPolicy(.prohibited)
    runChecks()
    exit(0)
}
app.setActivationPolicy(.accessory)
let live=LiveApp()
app.delegate=live
app.run()
