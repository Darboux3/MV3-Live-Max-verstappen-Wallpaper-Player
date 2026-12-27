import AppKit

final class Controls:NSObject,NSMenuDelegate {
    let menu=NSMenu(title:"MV3 Live")
    let settings=NSMenu(title:"轮播设置")
    let manager:Controller
    private var status:NSStatusItem?
    private var heading=NSMenuItem()
    private(set) var automatic=NSMenuItem(),timing=NSMenuItem()
    private(set) var next=NSMenuItem(),pause=NSMenuItem(),hide=NSMenuItem()
    private(set) var speed=NSMenuItem(),energy=NSMenuItem(),all=NSMenuItem()
    private(set) var fixedRows=[NSMenuItem](),delayRows=[NSMenuItem](),includedRows=[NSMenuItem]()
    private func add(_ targetMenu:NSMenu,_ title:String,_ action:Selector?=nil,
                     icon:String?=nil,tag:Int=0,key:String="")->NSMenuItem {
        let row=NSMenuItem(title:title,action:action,keyEquivalent:key)
        row.target=self
        row.isEnabled=action != nil
        row.tag=tag
        if let icon {
            let symbol=NSImage(systemSymbolName:icon,accessibilityDescription:title)
            symbol?.isTemplate=true
            row.image=symbol
        }
        targetMenu.addItem(row)
        return row
    }
    init(manager:Controller,install:Bool){
        self.manager=manager
        super.init()
        menu.autoenablesItems=false
        settings.autoenablesItems=false
        menu.delegate=self
        settings.delegate=self
        heading=add(menu,"MV3 Live",icon:"flag.checkered")
        automatic=add(menu,"自动轮播",#selector(toggleCycling))
        timing=add(menu,"轮播设置",icon:"timer")
        timing.isEnabled=true
        timing.submenu=settings
        next=add(menu,"下一张墙纸",#selector(nextScene),icon:"forward.end")
        settings.addItem(.sectionHeader(title:"切换间隔"))
        for delay in Delay.allCases {
            delayRows.append(add(settings,delay.text,#selector(changeInterval(_:)),tag:delay.rawValue))
        }
        settings.addItem(.separator())
        settings.addItem(.sectionHeader(title:"参与轮播的墙纸 · 至少两张"))
        for theme in Theme.allCases {
            includedRows.append(add(settings,theme.title,#selector(editList(_:)),tag:theme.index))
        }
        all=add(settings,"全部加入轮播",#selector(includeAll))
        menu.addItem(.separator())
        menu.addItem(.sectionHeader(title:"点选一张，固定循环"))
        for theme in Theme.allCases {
            let row=add(menu,theme.title,#selector(select(_:)),tag:theme.index)
            row.image=theme.menuImage
            row.toolTip="只播放「"+theme.title+"」，停止自动切换"
            fixedRows.append(row)
        }
        menu.addItem(.separator())
        pause=add(menu,"暂停播放",#selector(pauseResume),icon:"pause")
        speed=add(menu,"半速播放",#selector(toggleSpeed))
        energy=add(menu,"低电量模式下暂停",#selector(toggleEnergy))
        hide=add(menu,"暂时隐藏墙纸",#selector(hideShow),icon:"eye.slash")
        menu.addItem(.separator())
        _=add(menu,"退出并恢复原桌面",#selector(exitApp),key:"q")
        if install {
            let item=NSStatusBar.system.statusItem(withLength:NSStatusItem.squareLength)
            if let flag=NSImage(systemSymbolName:"flag.checkered",accessibilityDescription:"MV3 Live"){
                flag.isTemplate=true
                item.button?.image=flag
            } else {item.button?.title="3"}
            item.button?.setAccessibilityLabel("MV3 Live 墙纸")
            item.menu=menu
            status=item
        }
        manager.changed={ [weak self] in self?.update() }
        update()
    }
    func menuWillOpen(_ menu:NSMenu){update()}
    func update(){
        let p=manager.prefs
        heading.title="MV3 Live  ·  "+p.selection.title+"  ·  "+manager.summary
        status?.button?.toolTip=heading.title
        automatic.state=p.cycling ? .on : .off
        let period=p.delay == .clip ? "每段 "+manager.speedLabel : p.delay.text
        timing.title="轮播设置  ·  "+period
        for (d,row) in zip(Delay.allCases,delayRows) {
            row.state=p.delay==d ? .on : .off
            if d == .clip {row.title="每段播完切换（"+manager.speedLabel+"）"}
        }
        for (theme,row) in zip(Theme.allCases,fixedRows) {
            row.state=p.selection==theme ? .on : .off
            row.title=theme.title
            if theme==p.selection && p.cycling {row.title+="  ·  当前"}
        }
        for (theme,row) in zip(Theme.allCases,includedRows) {
            let inList=p.included.contains(theme)
            row.state=inList ? .on : .off
            row.isEnabled = !inList || p.included.count>2
        }
        all.isEnabled=p.included.count<Theme.allCases.count
        pause.title=manager.paused ? "继续播放" : "暂停播放"
        pause.image=NSImage(systemSymbolName:manager.paused ? "play" : "pause",accessibilityDescription:pause.title)
        pause.image?.isTemplate=true
        hide.title=manager.hidden ? "显示动态墙纸" : "暂时隐藏墙纸"
        hide.image=NSImage(systemSymbolName:manager.hidden ? "eye" : "eye.slash",accessibilityDescription:hide.title)
        hide.image?.isTemplate=true
        speed.state=p.halfTime ? .on : .off
        energy.state=p.lowPowerPause ? .on : .off
        energy.title=manager.powerHold ? "低电量模式下暂停（生效中）" : "低电量模式下暂停"
    }
    func present(){
        if let button=status?.button {
            menu.popUp(positioning:nil,at:NSPoint(x:0,y:button.bounds.minY),in:button)
        } else {
            menu.popUp(positioning:nil,at:NSEvent.mouseLocation,in:nil)
        }
    }
    func remove(){
        if let status {NSStatusBar.system.removeStatusItem(status)}
        status=nil
    }
    @objc private func toggleCycling(){manager.toggleAutomatic()}
    @objc private func nextScene(){manager.advance(manual:true)}
    @objc private func changeInterval(_ sender:NSMenuItem){
        if let d=Delay(rawValue:sender.tag){manager.setDelay(d)}
    }
    @objc private func select(_ sender:NSMenuItem){manager.setFixed(Theme.allCases[sender.tag])}
    @objc private func editList(_ sender:NSMenuItem){manager.editPlaylist(Theme.allCases[sender.tag])}
    @objc private func includeAll(){manager.includeAll()}
    @objc private func pauseResume(){manager.togglePause()}
    @objc private func toggleSpeed(){manager.toggleSpeed()}
    @objc private func toggleEnergy(){manager.toggleEnergy()}
    @objc private func hideShow(){manager.toggleHidden()}
    @objc private func exitApp(){NSApp.terminate(nil)}
}
