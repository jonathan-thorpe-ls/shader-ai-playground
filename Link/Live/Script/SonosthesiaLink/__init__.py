# The Link Remote Script (Link/Specs/LiveSession.md §7; Docs/Link/Design.md §21): the tree of
# `live/state` for the hub's Live bridge, beside the Link device, which keeps commands and time.
# Installed by linking this folder into the User Library's `Remote Scripts`, and chosen as a
# control surface with no input and no output.
from __future__ import absolute_import


def create_instance(c_instance):
    from .surface import SonosthesiaLink
    return SonosthesiaLink(c_instance)
