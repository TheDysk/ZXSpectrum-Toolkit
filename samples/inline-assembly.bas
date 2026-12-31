' BASIC with a Z80 routine: fills the attribute area with moving colour bars.
#MODEL 48k
#INT n
PAPER 0: INK 7: CLS
PRINT AT 10,8;"INLINE ASSEMBLY"
FOR n=0 TO 200
RANDOMIZE USR @bars
PAUSE 1
NEXT n
STOP
ASM
bars:   LD HL,phase
        INC (HL)
        LD A,(HL)
        LD HL,$5800
        LD C,24
row:    LD B,32
        PUSH AF
        RRCA
        RRCA
        AND %00111000
        OR 7
cell:   LD (HL),A
        INC HL
        DJNZ cell
        POP AF
        ADD A,8
        DEC C
        JR NZ,row
        RET
phase:  DEFB 0
END ASM
