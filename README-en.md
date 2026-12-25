**[简体中文](README.md)** | **English**
# ContextMenuManager
![](Logo/Logo.png)
------
> 🖱️ A program to manage the Windows right-click context menu.

This version is based on [ContextMenuManager by BluePointLilac][Upstream]. Its main goal is to stop software from turning context menu items back on after you have turned them off.

## New in this version
* **Items stay off**: items you turned off or deleted are recorded. When cloud drives, office suites and other software turn them back on or add them again after an update, they are turned off automatically. This is checked whenever the program opens; with "Automatic check" on, it is also checked after sign-in and then every few hours (1, 3, 6 hours or once a day) without opening the program
* **Turned-off items page**: see the current state of every record, remove records you do not need, check again, or add items you deleted before from the backup files. Records can be exported and then imported on another computer
* **New item reminder**: lists context menu items (including "Send to") that software has added, so you can turn off the ones you do not want
* **Search**: find items on all pages by name, program path or registry path, and turn them on or off right in the results (Ctrl+F)
* **"Open with" by file extension**: choose an extension such as .md to see the same programs as in the system menu, then hide or rename them. Two copies of the same program are listed separately and renamed separately
* **Windows 11**: manage the items that apps add to the new context menu, or switch to the classic context menu
* **New look**: redesigned interface and vector icons that stay sharp on high-DPI screens
* **Faster**: pages are kept after loading and show at once when you switch

![](Screenshot/DisabledRules-en.png)

![](Screenshot/Settings-en.png)

## Key features
* Enable and disable context menu options for files, folders, submenus (e.g. open, send to), Internet Explorer, and Win+X
* Modify menu names and icons
* Delete context menu entries
* Navigate menus in the registry or File Explorer
* Add custom menu items and commands

![](Screenshot/Screenshot-en.png)

## Build
There is no ready-made download at the moment, so you need to build the program yourself. Install Visual Studio (or the Build Tools with MSBuild), then run this in PowerShell:
```powershell
.\build.ps1
```
It builds two versions under `ContextMenuManager\bin\Release\`:

|Folder|Requires|For
|:--|:--|:--
|`net48`|.NET Framework 4.8|Windows 11 and 10 (included since 1903, install it on earlier versions)
|`net40`|.NET Framework 4.0 or later|Windows 7, 8 and others without 4.8

* The program needs administrator rights
* The new features were mainly tested on Windows 11, not on every older system
* The original author's version can be downloaded [here][UpstreamReleases]. It does not have the new features above

## Where data is kept
* Records of turned-off items, known menu items and the automatic check log: `%AppData%\ContextMenuManager`, shared by all versions of the program
* Settings, dictionaries and backups: `%AppData%\ContextMenuManager\Config` by default. You can move them to the program folder under "About → Settings"
* When the automatic check is on, a copy of the program is kept in `C:\Program Files\ContextMenuManager` and a scheduled task named `ContextMenuManager AutoCheck` is created. Both are removed when you turn it off

## Notices
* The program reads and changes many registry keys and files, so Windows Defender and other security software may report it by mistake. If that happens, add it to the exclusions yourself.
* Some special menu items (Shell extensions, file encryption(&Y)) may not be displayed in the context menu, but will still show as enabled within the program; this is normal.
* Different context menu manager programs may use different methods for disabling menu options. Using multiple managers at the same time is not recommended. While other programs may use destructive methods, this program utilizes the registry keys provided by the system to hide menu items when possible.
<br>If you have used other context menu managers in the past, use that program to restore the menu items before using this one in order to avoid any potential issues.
* This program is not designed to perform clean uninstalls; however, it can help you find the registry and file locations of menu items so that they can be modified. If you are not familiar with such operations, it is recommended you use the enable/disable functions only.

## Credits
* This is a modified version. Please do not report its problems to the original author
* The original program was developed by [BluePointLilac][Bilibili]. See the [original repository][Upstream] for how to contact or donate to the original author
* Main program icon from [EasyIcon][EasyIcon]

## Donations
This program is completely free. If this version helps you, you can donate any amount with Alipay or WeChat. Thank you for your support!<br>
![][Donate]

## License
[GPL-3.0](LICENSE)

  [Upstream]: https://github.com/BluePointLilac/ContextMenuManager
  [UpstreamReleases]: https://github.com/BluePointLilac/ContextMenuManager/releases
  [EasyIcon]: https://www.easyicon.net/1208132-mouse_icon.html
  [Bilibili]: https://space.bilibili.com/34492771
  [Donate]: ContextMenuManager/Properties/Resources/Images/Donate.png
