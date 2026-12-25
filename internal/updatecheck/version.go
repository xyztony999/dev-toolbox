package updatecheck

import "strings"

// semver 是 X.Y.Z 三段语义化版本的分量。
type semver [3]int

// parseSemver 解析 X.Y.Z 语义化版本，容忍前导 v/V。带预发布后缀
// （0.2.1-rc1）、构建元数据（0.2.1+build）、缺段或非数字一律视为不合法
// ——无法比较时结果为 unknown，不猜「有更新」（D0 规则 5/9）。刻意不引
// 入第三方 semver 库（go.mod 无此依赖，契约要求小而清晰的自实现）。
func parseSemver(s string) (semver, bool) {
	s = strings.TrimSpace(s)
	if strings.HasPrefix(s, "v") || strings.HasPrefix(s, "V") {
		s = s[1:]
	}
	parts := strings.Split(s, ".")
	if len(parts) != 3 {
		return semver{}, false
	}
	var v semver
	for i, part := range parts {
		if part == "" {
			return semver{}, false
		}
		n := 0
		for j := 0; j < len(part); j++ {
			ch := part[j]
			if ch < '0' || ch > '9' {
				return semver{}, false
			}
			n = n*10 + int(ch-'0')
			if n > 999_999_999 {
				return semver{}, false
			}
		}
		v[i] = n
	}
	return v, true
}

// compareSemver 逐段比较：a<b 返回 -1，相等返回 0，a>b 返回 1。
func compareSemver(a, b semver) int {
	for i := 0; i < 3; i++ {
		if a[i] != b[i] {
			if a[i] < b[i] {
				return -1
			}
			return 1
		}
	}
	return 0
}
