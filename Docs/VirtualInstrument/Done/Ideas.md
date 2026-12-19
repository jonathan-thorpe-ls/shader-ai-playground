This is a new development section, it aims to bring fine, intricate, expressive, organic control to the sound synthesis engine (see Docs/Sound) in VR based on touch and collision, hands and controllers. Other inputs such as voice with microphone input and facial expressions are to be considered also. We should think beyond MIDI as there are more degrees of freedom. We can you Docs/ControlChannels and Docs/ControlSignals, extending and improving existing representations. It live in a separate set of assemblies which has the sound and control assemblies as dependencies.

First steps will explore complex envelope interations for the new wavetable instruments (Docs/Sound). Many synthesizers have the ability to change their envelopes based on the velocity of the MIDI note and offer continuous control through after touch. We wan to extend this using:

- collision or touch incidence angle (grazing or perpendicular)
- object sharpness (think nail vs palm)
- object momentum (mass and velocity)
- aftertouch based on relative movement, twist

For the first phase demo scene should be very simple with scaled primitives contacting each other. Use channels for a detailed touch or collision description mapping to a channel for high level detailed note parameters which in turn go on to shape the dynamic character of notes / voices. Amonst other things envelopes and other time varying meachanisms, change the duration and shape of envelope phases, in particular attack and release and mix in continuou modulation.

This is a vague set of ideas and requirements which need a refinement phase.