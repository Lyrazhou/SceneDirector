# 版本规则

## 产品署名

- 出品：天琴工作室（Lyra Studio）
- 制作：海舟（Lyrazhou）

## 产品版本号

从 `v261130A` 开始：

```text
v + YYMMDD + 当日版本序号
```

其中当日版本序号从 `A` 开始递增：

- `v261130A`：2026 年 11 月 30 日当天第一个版本
- `v261130B`：同日第二个版本
- `v261201A`：2026 年 12 月 1 日当天第一个版本

## .NET 程序集版本

由于 Windows 程序集版本字段要求数字格式，工程同时保存数字化版本，例如：

```text
AssemblyVersion: 1.0.26130.1
FileVersion:     1.0.26130.1
Informational:   v261130G
```

用户可见版本以 `InformationalVersion` 和 GitHub Release 标签为准。
