"""Registry of the export plugins."""

_classes: dict[str, type] = {}
_aliases: dict[str, str] = {}
_instances: dict[str, object] = {}


def register(name: str, aliases: tuple[str, ...] = ()):
    """Class decorator: registers an exporter under a name and optional aliases."""

    def decorator(cls: type) -> type:
        for key in (name, *aliases):
            if key in _classes or key in _aliases:
                raise ValueError(f"exporter {key!r} is already registered")
        _classes[name] = cls
        for alias in aliases:
            _aliases[alias] = name
        return cls

    return decorator


def available() -> list[str]:
    """Names of all exporters, sorted, without aliases."""
    return sorted(_classes)


def get(name: str):
    """The exporter for a name or alias; the same instance on every call."""
    key = _aliases.get(name, name)
    if key not in _classes:
        raise KeyError(f"unknown exporter {name!r}; available: {', '.join(available())}")
    if key not in _instances:
        _instances[key] = _classes[key]()
    return _instances[key]
