The idea of this section is to create the tooling required to connect DAWs to game engines, some of these ideas have been explored sonosthesia v1 (C:\Users\jonathan.thorpe\Dev\sonosthesia\sonosthesia-unity-packages), this is sonosthesia v2 and is meant to be a full blown reimplementation. There are multiple components to this system:

# General notes

This whole system is meant to facilitate real time interaction between immersive and musical systems, performance and latency is key everywhere.

# Hub

This application is the heart of the connection process through which information circulates, it uses MIDI, OSC, websockects with custom binary formats or any other networking protocol to push and pull information from DAWs and game engines (Unity in the context of this repository). It offers a rich UI giving users detailed information of the current state, connected applications, transiting events etc... It also allows the user to activate and deactivate communication channels. It is also the hubs responsibility to advertise itself on the local network so that client applications (running game engine builds, in editor or any client app which knows the protocol). It can be implemented in anything, but strong networking, UI, performance and very low latency are priorities. 

As a basline for any DAW the hub should allow MIDI information to transit on the network. MIDI information should be written to a compact binary format which allows into to be sent through any data transfer protocol to and from client apps on the network, reducing connectivity friction. Start with MIDI/MPE, MIDI 2 and its more advanced features should be considered in later phases.


# M4L patches

Specialised M4L patches allow the Live to publish information to and received information (mostly commands) from the hub (triggered by the hub itself or connected clients). This includes:
- detailed LOM state expressed as compactly as possible, potentially diff updates, user selectable subset to avoid unecessarry data transfer
- rich tempo, bar, time signature, lookahead to future changes allowing powerful sync which is impossible with MIDI  
- any musical metadata should be publishable to inform real time generative processes on client apps 
- real time sound analysis on any track (energy in different bands, peak detection, various time and spectral analysis algorithms)
- giving playback commands, triggers or any of the more intricate ways Live can receive commands from specialist hardware should be investigated

Note DAWs including Live never communicate with client apps directly, only through the hub.

# Unity packages

Unity packages aim to allow connection to the hub, discovering it on the local network, publishing and receiving information streams. Linking up to the Docs\ControlSignals and Docs\ControlChannels sections is expected. Potential (non exhaustive) applications, include:

- virtual instruments driving synths in the DAWs through MIDI, MPE, MIDI 2, OSC
- immersive representation of the DAWs state (LOM in live), interactive elements allow commands to be sent emulating specialist hardware such as the Push 3
- reactive visuals informed by audio analysis, timing information, or any other available musical authoring or sonic data 


# Unreal and Godot

To be considered for later work. Functionality to be aligned on Unity packages.

