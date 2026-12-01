package signature

import (
	"encoding/json"
	"os"
	"testing"
)

type vectorFile struct {
	Key     string `json:"key"`
	Vectors []struct {
		JSON      string `json:"json"`
		Canonical string `json:"canonical"`
		HMAC      string `json:"hmac"`
	} `json:"vectors"`
}

func TestGoldenVectors(t *testing.T) {
	raw, err := os.ReadFile("../vectors/signature.json")
	if err != nil {
		t.Fatal(err)
	}
	var f vectorFile
	if err := json.Unmarshal(raw, &f); err != nil {
		t.Fatal(err)
	}
	for _, v := range f.Vectors {
		var payload any
		if err := json.Unmarshal([]byte(v.JSON), &payload); err != nil {
			t.Fatal(err)
		}
		c, err := Canonical(payload)
		if err != nil {
			t.Fatal(err)
		}
		if c != v.Canonical {
			t.Errorf("canonical\n got %s\nwant %s", c, v.Canonical)
		}
		s, _ := Sign(payload, f.Key)
		if s != v.HMAC {
			t.Errorf("hmac %s: got %s want %s", v.JSON, s, v.HMAC)
		}
	}
}

func TestHTMLCharsAreNotEscaped(t *testing.T) {
	c, _ := Canonical(map[string]any{"q": "a<b&c"})
	if c != `{"q":"a<b&c"}` {
		t.Errorf("got %s", c)
	}
}
