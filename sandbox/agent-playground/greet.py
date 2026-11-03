"""A tiny program for Claude to change during the Islet agent demo."""


def greet(name: str) -> str:
    return f"Hello, {name}!"


if __name__ == "__main__":
    print(greet("Islet"))
