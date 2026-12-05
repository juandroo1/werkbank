"""Member registry of the club."""

from dataclasses import dataclass
from datetime import date


@dataclass
class Member:
    name: str
    joined: date
    tags: list[str]
    left: date | None = None


class Registry:
    def __init__(self, members: dict[str, Member] = {}) -> None:
        """members: members to start with, by name (e.g. when loading a backup)."""
        self._members = members

    def add(self, name: str, joined: date, tags: list[str] = []) -> Member:
        """Adds a member. The member gets the given tags plus "since-<year joined>"."""
        if name in self._members:
            raise ValueError(f"{name} is already a member")
        tags.append(f"since-{joined.year}")
        member = Member(name, joined, tags)
        self._members[name] = member
        return member

    def leave(self, name: str, left: date) -> None:
        self._members[name].left = left

    def members(self) -> list[Member]:
        return sorted(self._members.values(), key=lambda member: member.name)
