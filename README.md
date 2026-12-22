**简体中文** | **[English](README-en.md)**
# ContextMenuManager
![](Logo/Logo.png)
------
> 🖱️ 一个纯粹的 Windows 右键菜单管理程序

这是在 [蓝点lilac 的 ContextMenuManager][Upstream] 基础上继续开发的版本，重点解决“关掉的右键菜单，过段时间又被软件自己打开”的问题。

## 这个版本新增的功能
* **自动关闭被重新打开的菜单**：关掉或删除过的菜单会记下来，网盘、办公软件等更新后把它们重新打开或加回来，会自动再关掉。每次打开程序时检查；开启“自动检查”后，不用打开程序，登录后和之后每隔几小时（1、3、6 小时或每天）也会检查
* **关闭记录**：查看每条记录现在的状态，删掉不要的，重新检查，或从备份里补进以前删除过的菜单；可以导出后在另一台电脑上导入，不用重新关一遍
* **新菜单提醒**：有软件新加了右键菜单（包括“发送到”）时列出来，勾选不要的直接关掉
* **搜索**：按名称、程序路径或注册表路径搜索各页面的菜单，直接在结果里开关（Ctrl+F）
* **按扩展名管理“打开方式”**：选一个扩展名（如 .md），列出的程序和系统右键菜单里看到的一致，可以隐藏、改名
* **Win11**：管理新式右键菜单里各应用的菜单项；一个开关切换到经典右键菜单
* **更快**：各页面加载后保留，切换时直接显示

![](Screenshot/DisabledRules.png)

![](Screenshot/Settings.png)

## 主要功能
* 启用或禁用文件、文件夹、新建、发送到、打开方式、自定义文件格式、IE浏览器、WinX等右键菜单项目
* 对上述场景右键菜单项目进行修改名称、修改图标、导航注册表位置、导航文件位置、永久删除等操作
* 对上述场景右键菜单自定义添加项目，自定义菜单命令

![](Screenshot/Screenshot.png)

## 编译
目前没有提供编译好的程序，需要自己编译。安装 Visual Studio（或 Build Tools，包含 MSBuild）后，在 PowerShell 里运行：
```powershell
.\build.ps1
```
会同时编译两个版本，在 `ContextMenuManager\bin\Release\` 下：

|文件夹|需要|适用于
|:--|:--|:--
|`net48`|.NET Framework 4.8|Win11、Win10（1903 起自带，更早的要安装）
|`net40`|.NET Framework 4.0 或更高|Win7、Win8 等没有 4.8 的系统

* 程序需要管理员权限运行
* 新功能主要在 Win11 上测试，旧系统上没有逐一测试
* 原作者的版本在 [这里][UpstreamReleases] 下载，不包含上面新增的功能

## 数据保存在哪里
* 关闭记录、见过的菜单、自动检查日志：`%AppData%\ContextMenuManager`，换新版本后接着用
* 设置、字典、备份：默认在 `%AppData%\ContextMenuManager\Config`，可以在“关于 → 程序设置”里改成放在程序所在的文件夹
* 开启自动检查时，会把程序复制一份到 `C:\Program Files\ContextMenuManager`，并建立计划任务 `ContextMenuManager AutoCheck`；关闭时会一起删掉

## 温馨提示
* 程序需要对大量的注册表项和文件进行读写删改操作，这些行为比较敏感，<br>
可能会被 Windows Defender 等误报为病毒，如发生此情况请自行添加进白名单。

* 一些特殊菜单项可能会受到其他因素影响导致不会直接显示在右键菜单中，<br>但是按照程序使用的通用规则在此程序中仍会显示为启用，这是正常的现象。

* 每个右键管理程序禁用菜单方法可能不同，建议不要同时使用多个右键菜单管理程序，<br>
大部分程序使用简单暴力的备份删除法，此程序尽可能使用了系统提供的键值进行隐藏，<br>
通过其他程序禁用的菜单项目，请先使用对应程序还原，不然可能无法在此程序中看到它。

* 此程序不用于清理未卸载干净的程序，但是可以帮助你快速定位菜单项相关注册表位置和文件位置，<br>你可以根据相关内容进行你的操作。如果你是一个电脑小白，建议只使用启用\禁用功能。

## 致谢
* 这是修改版，使用中遇到问题请不要找原作者
* 原程序由 [蓝点lilac][Bilibili] 开发，[原仓库][Upstream] 里有原作者的联系方式和捐赠方式
* 程序主图标来自 [EasyIcon][EasyIcon]，[程序按钮图标][AppImage] 主要来自 [阿里巴巴矢量图标资源库][IconFont]

## 捐赠
此程序完全免费。如果这个版本对你有帮助，可以用支付宝或微信扫码捐赠，金额随意，谢谢支持！<br>
![][Donate]

## 许可证
[GPL-3.0](LICENSE)

  [Upstream]: https://github.com/BluePointLilac/ContextMenuManager
  [UpstreamReleases]: https://github.com/BluePointLilac/ContextMenuManager/releases
  [EasyIcon]: https://www.easyicon.net/1208132-mouse_icon.html
  [AppImage]: ContextMenuManager/Properties/Resources/Images
  [IconFont]: https://www.iconfont.cn
  [Bilibili]: https://space.bilibili.com/34492771
  [Donate]: ContextMenuManager/Properties/Resources/Images/Donate.png
