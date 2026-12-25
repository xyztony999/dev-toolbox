package ipc

import (
	"dev-toolbox/internal/clientsettings"
	"dev-toolbox/internal/updatecheck"
)

// app.checkUpdate / settings.setUpdateCheck（契约 §4.4.2b，v1.2 检查更新
// 增量）。检查失败是业务结果（status=failed + 人话 message），不走错误帧、
// 不新增稳定码（GC-15）；窗口 / 门禁 / 复核等规则单一来源在 updatecheck
// 引擎，本层只做参数校验与接线（产品纪律 4）。

func (s *Service) handleAppCheckUpdate(call *Call) (any, error) {
	var p struct {
		Trigger string `json:"trigger"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if p.Trigger != updatecheck.TriggerManual && p.Trigger != updatecheck.TriggerAuto {
		return nil, &RPCError{
			Code:    codeInvalidParams,
			Message: "invalid params: trigger must be \"manual\" or \"auto\"",
			Data:    &errorData{Code: codeInvalidRequest},
		}
	}
	// currentVersion 与 service.hello 的 serviceVersion 同源（s.version）。
	// 取消随 call ctx 透传：连接断开即取消进行中的出站请求。
	return s.updater.Check(callOrBackground(call), p.Trigger, s.version), nil
}

func (s *Service) handleSettingsSetUpdateCheck(call *Call) (any, error) {
	var p struct {
		Enabled          *bool  `json:"enabled"`
		ExpectedRevision uint64 `json:"expectedRevision"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if p.Enabled == nil {
		// enabled 必填（契约 params 标 *）；bool 缺参无法用零值区分，
		// 用指针显式校验 → -32602 / INVALID_REQUEST。
		return nil, &RPCError{
			Code:    codeInvalidParams,
			Message: "invalid params: enabled is required",
			Data:    &errorData{Code: codeInvalidRequest},
		}
	}
	updated, err := clientsettings.SetAutoCheckUpdates(*p.Enabled, p.ExpectedRevision)
	if err != nil {
		return nil, err
	}
	// 开关变更发布 event.settings（§4.5 v1.2：关闭后各出口立即清除红点
	// 与提示条）。UpdateCheckState 的写入不经本方法（只由 app.checkUpdate
	// 完成，且不发事件、不动 revision）。
	s.hub.PublishSettings(updated.Revision)
	return settingsViewFrom(updated)
}
