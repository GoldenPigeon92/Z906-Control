"""Pydantic request models for the HTTP API."""

from __future__ import annotations

from pydantic import BaseModel, Field, model_validator


class PowerRequest(BaseModel):
    on: bool


class MuteRequest(BaseModel):
    on: bool


class InputRequest(BaseModel):
    input: str = Field(examples=["optical-1"])


class EffectRequest(BaseModel):
    effect: str = Field(examples=["4.1"])


class VolumeRequest(BaseModel):
    channel: str = Field(examples=["main"])
    level: int | None = Field(default=None, ge=0, le=43)
    delta: int | None = Field(default=None)

    @model_validator(mode="after")
    def _exactly_one(self) -> "VolumeRequest":
        if (self.level is None) == (self.delta is None):
            raise ValueError("provide exactly one of 'level' or 'delta'")
        return self


class ServerUrlRequest(BaseModel):
    server_url: str = Field(examples=["http://192.168.0.16:8086"])
