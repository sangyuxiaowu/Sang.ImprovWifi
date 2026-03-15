# ImprovWifi.Demo.Linux.Aot 运行说明

本文档仅针对 `ImprovWifi.Demo.Linux.Aot` 的实际联调与排障结论。

## 1. 目标环境

- 板端: Linux (示例: RK3506)
- 运行程序: `./ImprovWifi.Demo.Linux.Aot`
- 蓝牙适配器: 默认 `hci0`

## 2. 已验证通过的流程

以下流程已完成端到端验证:

1. 启动 Demo，成功开始广播
2. 手机/配网工具发现设备并连接
3. Identify -> Authorize -> 输入 Wi-Fi 凭据
4. 设备返回 RPC Result URL
5. 停止程序后再次启动，仍可重复完成流程

## 3. Native so 替换测试方式

本项目支持只替换 native so 进行快速回归:

- so 路径:
  - `ImprovWifi.Transport.Linux.Aot/runtimes/linux-arm/native/libimprovwifi_transport_linux.so`
- 将新 so 拷贝到板端运行目录对应位置后，重新启动 Demo 即可。

## 4. 常见问题与当前策略

启动时报 `Native error code: -153`

该错误对应广告注册失败 (`RegisterAdvertisement`)。

当前 native 侧已加入以下稳定性策略:

1. 多级广告降级尝试:
   - `default`
   - `no-tx-power`
   - `short-name`
   - `non-discoverable`
   - `empty-name`
2. 每次启动使用唯一 D-Bus 对象路径，避免路径残留冲突
3. 最后失败时执行适配器恢复路径 (power-cycle) 后再尝试注册
4. 启动时打印广告管理器容量信息:
   - `ActiveInstances`
   - `SupportedInstances`


## 5. 运行示例

```bash
./ImprovWifi.Demo.Linux.Aot
```

启动后会提示输入 `Redirect URL`，完成配网后会打印 `rpc result` 与解析后的 `redirect url`。

## 6. 调试建议

若后续再次遇到 BLE 启动失败，请优先保留以下日志:

- `[improv-native] LEAdvertisingManager1 ActiveInstances=..., SupportedInstances=...`
- `[improv-native] RegisterAdvertisement attempt '...' failed: ...`
- 是否出现恢复日志:
  - `trying adapter power-cycle recovery`
  - `succeeded after adapter power-cycle recovery`

这些日志可直接用于判断是容量占用、字段兼容、还是蓝牙服务状态问题。
