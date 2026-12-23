// Package signature 는 서비스 간 메시지 서명 예제다. 규칙은 ../ts/signature.ts 머리말과 같다.
package signature

import (
	"bytes"
	"crypto/hmac"
	"crypto/sha256"
	"encoding/base64"
	"encoding/json"
	"fmt"
	"math"
	"sort"
	"strconv"
)

// Canonical 은 json.Unmarshal 로 읽은 값(map[string]any, []any, float64, string, bool, nil)을 받는다.
func Canonical(v any) (string, error) {
	var b bytes.Buffer
	if err := write(&b, v); err != nil {
		return "", err
	}
	return b.String(), nil
}

func write(b *bytes.Buffer, v any) error {
	switch x := v.(type) {
	case nil:
		b.WriteString("null")
	case bool:
		b.WriteString(strconv.FormatBool(x))
	case float64:
		if math.IsNaN(x) || math.IsInf(x, 0) {
			return fmt.Errorf("서명 대상에 NaN, Infinity 는 쓸 수 없다")
		}
		// json.Marshal 의 float64 표기는 이 예제의 값 범위에서 JS 와 같다
		out, _ := json.Marshal(x)
		b.Write(out)
	case string:
		return writeString(b, x)
	case []any:
		b.WriteByte('[')
		first := true
		for _, e := range x {
			if e == nil {
				continue
			}
			if !first {
				b.WriteByte(',')
			}
			first = false
			if err := write(b, e); err != nil {
				return err
			}
		}
		b.WriteByte(']')
	case map[string]any:
		keys := make([]string, 0, len(x))
		for k, e := range x {
			if e != nil {
				keys = append(keys, k)
			}
		}
		sort.Strings(keys)
		b.WriteByte('{')
		for i, k := range keys {
			if i > 0 {
				b.WriteByte(',')
			}
			if err := writeString(b, k); err != nil {
				return err
			}
			b.WriteByte(':')
			if err := write(b, x[k]); err != nil {
				return err
			}
		}
		b.WriteByte('}')
	default:
		return fmt.Errorf("서명할 수 없는 타입: %T", v)
	}
	return nil
}

// 기본 Encoder 는 <, >, & 를 < 처럼 바꾼다. 다른 언어와 어긋나므로 끈다.
func writeString(b *bytes.Buffer, s string) error {
	var tmp bytes.Buffer
	enc := json.NewEncoder(&tmp)
	enc.SetEscapeHTML(false)
	if err := enc.Encode(s); err != nil {
		return err
	}
	b.Write(bytes.TrimRight(tmp.Bytes(), "\n"))
	return nil
}

func Sign(payload any, key string) (string, error) {
	c, err := Canonical(payload)
	if err != nil {
		return "", err
	}
	m := hmac.New(sha256.New, []byte(key))
	m.Write([]byte(c))
	return base64.StdEncoding.EncodeToString(m.Sum(nil)), nil
}
