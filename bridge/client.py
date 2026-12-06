import httpx

BASE_URL = "http://127.0.0.1:8765"


def ask_claude(prompt: str, timeout: float = 300) -> str:
    response = httpx.post(f"{BASE_URL}/chat", json={"prompt": prompt}, timeout=timeout)
    response.raise_for_status()
    data = response.json()

    if "error" in data:
        raise RuntimeError(data.get("message", data["error"]))

    return data["response"]


if __name__ == "__main__":
    print(ask_claude("Responda apenas CLAUDE_SDK_OK"))
