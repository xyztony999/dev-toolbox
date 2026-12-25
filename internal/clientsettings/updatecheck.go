package clientsettings

// 检查更新的设置面（契约 §4.4.2b / §4.4.3 v1.2 增量）：
//   - SetAutoCheckUpdates 写自动检查开关（用户偏好，revision+1）；
//   - SaveUpdateCheckState 记录上次检查结果（本机状态，不动 revision）。
//
// 两者都沿承既有纪律：文件锁串行化 + 临时文件原子替换（GC-04）。

// SetAutoCheckUpdates 写自动检查更新开关，返回新设置。与既有 settings 写
// 方法家族同语义：expectedRevision 为 0 或缺省时跳过乐观锁校验，非 0 与
// 当前 revision 不符返回 ErrConflict；成功后 revision+1。event.settings
// 的发布由 IPC 层完成，本包不感知通道。
func SetAutoCheckUpdates(enabled bool, expectedRevision uint64) (Settings, error) {
	path, err := SettingsPath()
	if err != nil {
		return Settings{}, err
	}
	unlock, err := lock(path)
	if err != nil {
		return Settings{}, err
	}
	defer unlock()
	current, _, err := readSettings(path)
	if err != nil {
		return Settings{}, err
	}
	if current.Revision != expectedRevision && expectedRevision != 0 {
		return Settings{}, ErrConflict
	}
	current.AutoCheckUpdates = &enabled
	current.Revision++
	if err := writeSettings(path, current); err != nil {
		return Settings{}, err
	}
	return current, nil
}

// SaveUpdateCheckState 记录上次检查结果（UpdateCheckState 值对象落盘）。
// 本机状态写入不递增 revision——这是「状态写入不发布 event.settings」的
// 语义前提（契约 §4.4.2b 副作用行）。写入失败如实返回，由调用方决定
// 是否影响本次检查结论。
func SaveUpdateCheckState(state UpdateCheckState) error {
	path, err := SettingsPath()
	if err != nil {
		return err
	}
	unlock, err := lock(path)
	if err != nil {
		return err
	}
	defer unlock()
	current, _, err := readSettings(path)
	if err != nil {
		return err
	}
	current.UpdateCheck = &state
	return writeSettings(path, current)
}
