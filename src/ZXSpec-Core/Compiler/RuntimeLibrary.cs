using System.Text.RegularExpressions;
namespace ZXSpec.Core.Compiler;

/// <summary>
/// Z80 helper routines linked on demand. Each routine starts at a ";;name" line; anything it mentions (rt_* routines or bs_*
/// variables) is pulled in automatically, so programs only carry what they use.
/// </summary>
public static class RuntimeLibrary
{
    /// <summary>Zero-initialised workspace variables, not stored in the output file.</summary>
    public static readonly Dictionary<string, int> Variables = new() { ["bs_sp"] = 2, ["bs_data"] = 2, ["bs_heap"] = 2, ["bs_hdr"] = 34, ["bs_buf"] = 128, ["bs_spw"] = 2, ["bs_rle"] = 4, ["bs_bank"] = 1, ["bs_dosb"] = 2, ["bs_cat"] = 13 * 65, ["bs_name"] = 32, ["bs_play"] = 2 };

    const string Source = """
;;rt_pushi
; push signed HL onto the calculator stack
rt_pushi:
 LD A,H
 RLA
 SBC A,A
 LD E,A
 LD D,L
 LD C,H
 XOR A
 LD B,A
 JP $2AB6
;;rt_popi
; pop calculator value as signed integer in HL, rounded like the ROM does
rt_popi:
 CALL $2DA2
 JP C,$1E9F
 LD H,B
 LD L,C
 JR Z,.pos
 XOR A
 SUB L
 LD L,A
 SBC A,A
 SUB H
 LD H,A
.pos:
 RET
;;rt_popw
; pop calculator value as unsigned word in HL (error B if negative)
rt_popw:
 CALL $1E99
 LD H,B
 LD L,C
 RET
;;rt_popf
; pop calculator value to 5 bytes at HL
rt_popf:
 EX DE,HL
 LD HL,($5C65)
 LD BC,-5
 ADD HL,BC
 LD ($5C65),HL
 LD BC,5
 LDIR
 RET
;;rt_popb
; pop calculator value: NZ if it is not zero
rt_popb:
 LD HL,($5C65)
 DEC HL
 DEC HL
 LD A,(HL)
 DEC HL
 OR (HL)
 DEC HL
 DEC HL
 OR (HL)
 LD ($5C65),HL
 RET
;;rt_byte
; HL must be 0-255; returned in A
rt_byte:
 LD A,H
 OR A
 LD A,L
 RET Z
 JP $1E9F
;;rt_pokb
; pop a POKE value: -255 to 255, returned in A
rt_pokb:
 CALL $2DD5
 JP C,$1E9F
 RET Z
 NEG
 RET
;;rt_poki
; POKE value in HL (-255 to 255), returned in A
rt_poki:
 LD A,H
 OR A
 LD A,L
 RET Z
 INC H
 RET Z
 JP $1E9F
;;rt_lts
; carry set if HL < DE (signed)
rt_lts:
 LD A,H
 XOR D
 JP M,.d
 SBC HL,DE
 RET
.d:
 LD A,H
 RLA
 RET
;;rt_mul
; HL = HL * DE (low 16 bits)
rt_mul:
 LD B,H
 LD C,L
 LD HL,0
 LD A,16
.l:
 ADD HL,HL
 RL E
 RL D
 JR NC,.n
 ADD HL,BC
.n:
 DEC A
 JR NZ,.l
 RET
;;rt_mulc
; checked signed multiply, error 6 on overflow
rt_mulc:
 PUSH HL
 PUSH DE
 CALL rt_pushi
 POP HL
 CALL rt_pushi
 RST $28
 DEFB $04,$38
 CALL rt_popi
 POP DE
 LD A,H
 RET
;;rt_mulh
; HL = high word of unsigned HL * DE
rt_mulh:
 LD B,H
 LD C,L
 LD HL,0
 LD A,16
.l:
 SRL D
 RR E
 JR NC,.n
 ADD HL,BC
.n:
 RR H
 RR L
 DEC A
 JR NZ,.l
 RET
;;rt_div
; HL = floor(HL / DE), signed
rt_div:
 LD A,D
 OR E
 JR NZ,.ok
 RST $08
 DEFB $05
.ok:
 LD A,H
 XOR D
 PUSH AF
 BIT 7,D
 CALL NZ,.negde
 BIT 7,H
 CALL NZ,.neghl
 LD B,H
 LD C,L
 LD HL,0
 LD A,16
.l:
 SLA C
 RL B
 ADC HL,HL
 JR C,.s
 SBC HL,DE
 JR NC,.o
 ADD HL,DE
 JR .n
.s:
 OR A
 SBC HL,DE
.o:
 INC C
.n:
 DEC A
 JR NZ,.l
 POP AF
 RLA
 LD A,H
 LD D,L
 LD H,B
 LD L,C
 RET NC
 OR D
 JR Z,.neghl
 INC HL
.neghl:
 XOR A
 SUB L
 LD L,A
 SBC A,A
 SUB H
 LD H,A
 RET
.negde:
 XOR A
 SUB E
 LD E,A
 SBC A,A
 SUB D
 LD D,A
 RET
;;rt_abs
rt_abs:
 BIT 7,H
 RET Z
 XOR A
 SUB L
 LD L,A
 SBC A,A
 SUB H
 LD H,A
 RET
;;rt_sgn
rt_sgn:
 LD A,H
 OR L
 RET Z
 BIT 7,H
 LD HL,1
 RET Z
 LD HL,-1
 RET
;;rt_seed
; next random seed in HL, exactly as the ROM's RND
rt_seed:
 LD DE,($5C76)
 LD HL,0
 LD C,L
 LD A,75
 LD B,8
.l:
 ADD HL,HL
 RL C
 RLCA
 JR NC,.n
 ADD HL,DE
 JR NC,.n
 INC C
.n:
 DJNZ .l
 LD DE,75
 ADD HL,DE
 JR NC,.a
 INC C
.a:
 LD E,C
 LD D,0
 OR A
 SBC HL,DE
 JR NC,.b
 INC HL
.b:
 DEC HL
 LD ($5C76),HL
 RET
;;rt_rnd
; push RND
rt_rnd:
 CALL rt_seed
 LD B,H
 LD C,L
 CALL $2D2B
 RST $28
 DEFB $3D,$38
 LD A,(HL)
 OR A
 RET Z
 SUB $10
 LD (HL),A
 RET
;;rt_prt
; open stream A and reset temporary colours
rt_prt:
 CALL $1601
 JP $0D4D
;;rt_tmps
rt_tmps:
 RES 0,(IY+2)
 JP $0D4D
;;rt_ctrl
; send control code C with parameter A
rt_ctrl:
 PUSH AF
 LD A,C
 RST $10
 POP AF
 RST $10
 RET
;;rt_perm
; permanent colour change: control code C, value A
rt_perm:
 PUSH AF
 PUSH BC
 LD A,2
 CALL $1601
 CALL $0D4D
 POP BC
 POP AF
 CALL rt_ctrl
 LD HL,($5C8F)
 LD ($5C8D),HL
 LD HL,$5C91
 LD A,(HL)
 RLCA
 XOR (HL)
 AND $AA
 XOR (HL)
 LD (HL),A
 RET
;;rt_at
; PRINT AT D,E
rt_at:
 LD A,22
 RST $10
 LD A,D
 RST $10
 LD A,E
 RST $10
 RET
;;rt_tab
rt_tab:
 LD A,23
 RST $10
 LD A,L
 RST $10
 LD A,H
 RST $10
 RET
;;rt_prs
; print the string on the calculator stack
rt_prs:
 CALL $2BF1
 JP $203C
;;rt_slice
; slice the string on the calculator stack: DE = first, HL = last (1 based)
rt_slice:
 PUSH DE
 PUSH HL
 CALL $2BF1
 POP HL
 EX (SP),HL
 EX DE,HL
; HL = address, DE = first, BC = length, (SP) = last
 EX (SP),HL
; HL = last, (SP) = address
 PUSH HL
 OR A
 SBC HL,DE
 POP HL
 JR C,.empty
 LD A,D
 OR E
 JR Z,.err
 PUSH HL
 SCF
 SBC HL,BC
 POP HL
 JR NC,.err
 OR A
 SBC HL,DE
 INC HL
 LD B,H
 LD C,L
 POP HL
 ADD HL,DE
 DEC HL
 EX DE,HL
 JP $2AB2
.err:
 RST $08
 DEFB $02
.empty:
 POP DE
 LD BC,0
 JP $2AB2
;;rt_slen
; HL = length of the string on top of the calculator stack (not removed)
rt_slen:
 LD HL,($5C65)
 DEC HL
 LD D,(HL)
 DEC HL
 LD E,(HL)
 EX DE,HL
 RET
;;rt_idx
; check subscript HL against dimension DE, return HL-1
rt_idx:
 DEC HL
 PUSH HL
 OR A
 SBC HL,DE
 POP HL
 RET C
 RST $08
 DEFB $02
;;rt_pushs
; push string variable at HL (address, length)
rt_pushs:
 LD E,(HL)
 INC HL
 LD D,(HL)
 INC HL
 LD C,(HL)
 INC HL
 LD B,(HL)
 JP $2AB2
;;rt_pops
; pop string descriptor to HL (address, length) without copying
rt_pops:
 PUSH HL
 CALL $2BF1
 POP HL
 LD (HL),E
 INC HL
 LD (HL),D
 INC HL
 LD (HL),C
 INC HL
 LD (HL),B
 RET
;;rt_put
; copy the string on the calculator stack to HL, padded or cut to BC characters
rt_put:
 PUSH HL
 PUSH BC
 CALL $2BF1
 POP HL
; HL = room, BC = length, DE = source, (SP) = destination
 EX (SP),HL
 EX DE,HL
; HL = source, DE = destination, (SP) = room
.l:
 EX (SP),HL
 LD A,H
 OR L
 JR Z,.end
 DEC HL
 EX (SP),HL
 LD A,B
 OR C
 LD A,32
 JR Z,.pad
 LD A,(HL)
 INC HL
 DEC BC
.pad:
 LD (DE),A
 INC DE
 JR .l
.end:
 POP HL
 RET
;;rt_lets
; assign the string on the calculator stack to the variable at HL (address, length); storage lives on the heap
rt_lets:
 PUSH HL
 CALL $2BF1
 POP HL
 PUSH HL
 LD A,(HL)
 INC HL
 LD H,(HL)
 LD L,A
 OR H
 JR Z,.new
; room in the existing block?
 DEC HL
 LD A,(HL)
 DEC HL
 PUSH DE
 LD E,(HL)
 LD D,A
 EX DE,HL
 OR A
 SBC HL,BC
 POP HL
 EX DE,HL
 JR NC,.fits
; too small: mark the block free
 DEC HL
 LD (HL),0
 DEC HL
 LD (HL),0
.new:
 LD A,B
 OR C
 JR NZ,.some
 POP HL
 LD (HL),A
 INC HL
 LD (HL),A
 INC HL
 LD (HL),A
 INC HL
 LD (HL),A
 RET
.some:
 POP HL
 PUSH HL
 CALL rt_alloc
; HL = new block data, DE = source, BC = length
 EX DE,HL
 JR .copy
.fits:
 INC HL
 INC HL
 EX DE,HL
.copy:
; HL = source, DE = block data, BC = length
 EX (SP),HL
 LD (HL),E
 INC HL
 LD (HL),D
 INC HL
 LD (HL),C
 INC HL
 LD (HL),B
 POP HL
 LD A,B
 OR C
 RET Z
 LDIR
 RET
;;rt_alloc
; HL = owner variable, BC = size, DE = source string (kept valid): returns HL = data address
rt_alloc:
 CALL .try
 RET NC
; not enough room: move the source to safety, compact the heap and try again
 PUSH HL
 PUSH BC
 PUSH DE
 RST $30
 POP HL
 POP BC
 PUSH DE
 PUSH BC
 LDIR
 CALL rt_gc
 POP BC
 POP DE
 POP HL
 CALL .try
 RET NC
 RST $08
 DEFB $03
.try:
 PUSH DE
 EX DE,HL
 LD HL,(bs_heap)
 PUSH HL
 ADD HL,BC
 JR C,.full
 PUSH BC
 LD BC,4
 ADD HL,BC
 POP BC
 JR C,.full
 PUSH DE
 LD DE,heap_end
 OR A
 SBC HL,DE
 ADD HL,DE
 POP DE
 JR NC,.full
 LD (bs_heap),HL
 POP HL
 LD (HL),E
 INC HL
 LD (HL),D
 INC HL
 LD (HL),C
 INC HL
 LD (HL),B
 INC HL
 POP DE
 OR A
 RET
.full:
 POP HL
 EX DE,HL
 POP DE
 SCF
 RET
;;rt_gc
; slide live blocks down over free ones. Block = owner address, capacity, data
rt_gc:
 LD HL,heap_start
 LD D,H
 LD E,L
.l:
 PUSH DE
 LD DE,(bs_heap)
 OR A
 SBC HL,DE
 ADD HL,DE
 POP DE
 JR NC,.end
 LD C,(HL)
 INC HL
 LD B,(HL)
 INC HL
 LD A,B
 OR C
 JR NZ,.live
 LD C,(HL)
 INC HL
 LD B,(HL)
 INC HL
 ADD HL,BC
 JR .l
.live:
; BC = owner: point it at the new data address DE+4
 PUSH HL
 LD H,B
 LD L,C
 INC DE
 INC DE
 INC DE
 INC DE
 LD (HL),E
 INC HL
 LD (HL),D
 DEC DE
 DEC DE
 DEC DE
 DEC DE
 POP HL
 LD C,(HL)
 INC HL
 LD B,(HL)
 DEC HL
 DEC HL
 DEC HL
 INC BC
 INC BC
 INC BC
 INC BC
 LDIR
 JR .l
.end:
 LD (bs_heap),DE
 RET
;;rt_inkey
rt_inkey:
 CALL $028E
 LD C,0
 JR NZ,.none
 CALL $031E
 JR NC,.none
 DEC D
 LD E,A
 CALL $0333
 PUSH AF
 LD BC,1
 RST $30
 POP AF
 LD (DE),A
 LD C,1
.none:
 LD B,0
 JP $2AB2
;;rt_ink1
; key code in HL, 0 if none: used for INKEY$="x" and CODE INKEY$
rt_ink1:
 LD HL,0
 PUSH HL
 CALL $028E
 POP HL
 LD C,0
 RET NZ
 CALL $031E
 LD HL,0
 RET NC
 DEC D
 LD E,A
 CALL $0333
 LD L,A
 LD H,0
 RET
;;rt_attr
; HL = ATTR (D,E)
rt_attr:
 LD A,D
 CP 24
 JP NC,$1E9F
 LD L,D
 LD H,0
 ADD HL,HL
 ADD HL,HL
 ADD HL,HL
 ADD HL,HL
 ADD HL,HL
 LD D,$58
 ADD HL,DE
 LD L,(HL)
 LD H,0
 RET
;;rt_point
; HL = POINT (C,B)
rt_point:
 CALL $22AA
 LD B,A
 INC B
 LD A,(HL)
.l:
 RLCA
 DJNZ .l
 AND 1
 LD L,A
 LD H,0
 RET
;;rt_draw
; DRAW HL,DE (signed)
rt_draw:
 PUSH DE
 CALL .sa
 LD C,A
 LD E,D
 POP HL
 PUSH DE
 CALL .sa
 LD B,A
 POP HL
 LD E,L
 JP $24BA
.sa:
 LD D,1
 BIT 7,H
 JR Z,.p
 LD D,$FF
 XOR A
 SUB L
 LD L,A
 SBC A,A
 SUB H
 LD H,A
.p:
 LD A,H
 OR A
 JP NZ,$1E9F
 LD A,L
 RET
;;rt_usr
; call machine code at HL, result in HL
rt_usr:
 LD B,H
 LD C,L
 CALL .go
 LD IY,$5C3A
 LD H,B
 LD L,C
 RET
.go:
 JP (HL)
;;rt_busr
; call machine code at HL in RAM bank A, result in HL
rt_busr:
 LD D,A
 LD A,($5B5C)
 PUSH AF
 LD A,D
 CALL rt_page
 CALL rt_usr
 POP AF
 AND 7
 JP rt_page
;;rt_page
; page RAM bank A into $C000
rt_page:
 PUSH BC
 PUSH HL
 DI
 LD HL,$5B5C
 AND 7
 LD B,A
 LD A,(HL)
 AND $F8
 OR B
 LD (HL),A
 LD BC,$7FFD
 OUT (C),A
 EI
 POP HL
 POP BC
 RET
;;rt_flip0
; show the screen in bank 5 (A=0) or the shadow screen in bank 7 (A=8)
rt_flip0:
 DI
 LD HL,$5B5C
 LD B,A
 LD A,(HL)
 AND $F7
 OR B
 LD (HL),A
 LD BC,$7FFD
 OUT (C),A
 EI
 RET
;;rt_flip
; publish: copy the working screen at $4000 to the shadow screen
rt_flip:
 LD A,($5B5C)
 AND 7
 PUSH AF
 LD A,7
 CALL rt_page
 HALT
 LD HL,$4000
 LD DE,$C000
 LD BC,6912
 LDIR
 POP AF
 JP rt_page
;;rt_goto
; jump to the first line numbered HL or higher
rt_goto:
 EX DE,HL
 LD HL,linetab
.l:
 LD C,(HL)
 INC HL
 LD B,(HL)
 INC HL
 LD A,C
 SUB E
 LD A,B
 SBC A,D
 JR NC,.hit
 INC HL
 INC HL
 JR .l
.hit:
 LD A,(HL)
 INC HL
 LD H,(HL)
 LD L,A
 JP (HL)
;;rt_rest
; computed RESTORE HL
rt_rest:
 EX DE,HL
 LD HL,datatab
.l:
 LD C,(HL)
 INC HL
 LD B,(HL)
 INC HL
 LD A,C
 SUB E
 LD A,B
 SBC A,D
 JR NC,.hit
 INC HL
 INC HL
 JR .l
.hit:
 LD A,(HL)
 INC HL
 LD H,(HL)
 LD L,A
 LD (bs_data),HL
 RET
;;rt_eod
rt_eod:
 RST $08
 DEFB $0D
;;rt_rdb
; read next DATA byte into HL
rt_rdb:
 LD HL,(bs_data)
 LD DE,data_end
 OR A
 SBC HL,DE
 JR NC,rt_eod
 ADD HL,DE
 LD E,(HL)
 LD D,0
 INC HL
 LD (bs_data),HL
 EX DE,HL
 RET
;;rt_rdw
; read next DATA word into HL
rt_rdw:
 LD HL,(bs_data)
 LD DE,data_end
 OR A
 SBC HL,DE
 JR NC,rt_eod
 ADD HL,DE
 LD E,(HL)
 INC HL
 LD D,(HL)
 INC HL
 LD (bs_data),HL
 EX DE,HL
 RET
;;rt_read
; push next general DATA item: 0 = float, 1 = word, 2 = string, 3 = expression, 4 = byte, 255 = end
rt_read:
 LD HL,(bs_data)
 LD A,(HL)
 INC HL
 CP 255
 JR Z,rt_eod
 OR A
 JR NZ,.a
 CALL $33B4
 LD (bs_data),HL
 RET
.a:
 DEC A
 JR NZ,.b
 LD E,(HL)
 INC HL
 LD D,(HL)
.sv:
 INC HL
 LD (bs_data),HL
 EX DE,HL
 JP rt_pushi
.b:
 DEC A
 JR NZ,.c
 LD C,(HL)
 INC HL
 LD B,(HL)
 INC HL
 LD D,H
 LD E,L
 ADD HL,BC
 LD (bs_data),HL
 JP $2AB2
.c:
 DEC A
 JR NZ,.d
 LD E,(HL)
 INC HL
 LD D,(HL)
 INC HL
 LD (bs_data),HL
 EX DE,HL
 JP (HL)
.d:
 LD E,(HL)
 LD D,0
 JR .sv
;;rt_blk
; copy BC DATA bytes to HL, returning the last one in A
rt_blk:
 PUSH HL
 LD HL,(bs_data)
 PUSH HL
 ADD HL,BC
 LD DE,data_end+1
 OR A
 SBC HL,DE
 JP NC,rt_eod
 POP HL
 POP DE
 LDIR
 LD (bs_data),HL
 DEC HL
 LD A,(HL)
 RET
;;rt_forf
; float loop at HL (value, limit, step): carry set when finished
rt_forf:
 PUSH HL
 CALL $33B4
 CALL $33B4
 INC HL
 LD A,(HL)
 POP HL
 PUSH HL
 RLA
 JR NC,.up
 RST $28
 DEFB $01,$38
.up:
 RST $28
 DEFB $03,$37,$38
 CALL rt_popb
 POP HL
 RET Z
 SCF
 RET
;;rt_nxtf
; add step to float loop variable at HL and test it
rt_nxtf:
 PUSH HL
 CALL $33B4
 LD DE,5
 ADD HL,DE
 CALL $33B4
 RST $28
 DEFB $0F,$38
 POP HL
 PUSH HL
 CALL rt_popf
 POP HL
 JR rt_forf
;;rt_brk
; stop with report L if BREAK is held
rt_brk:
 CALL $1F54
 RET C
 RST $08
 DEFB $14
;;rt_ovf
rt_ovf:
 RST $08
 DEFB $0A
;;rt_stk
; debug check: error 4 when the machine stack nears the calculator stack
rt_stk:
 LD HL,($5C65)
 LD DE,120
 ADD HL,DE
 SBC HL,SP
 RET C
 RST $08
 DEFB $03
;;rt_key
; wait for a key, return code in A
rt_key:
 SET 3,(IY+1)
 RES 5,(IY+1)
.w:
 HALT
 BIT 5,(IY+1)
 JR Z,.w
 LD A,($5C08)
 RET
;;rt_input
; read a line in the lower screen, push it as a string
rt_input:
 LD HL,bs_buf
 LD B,0
.l:
 PUSH HL
 PUSH BC
 LD A,95
 RST $10
 LD A,8
 RST $10
 CALL rt_key
 POP BC
 POP HL
 CP 226
 JR NZ,.ns
 RST $08
 DEFB $10
.ns:
 CP 13
 JR Z,.end
 CP 12
 JR NZ,.ch
 LD A,B
 OR A
 JR Z,.l
 DEC HL
 DEC B
 PUSH HL
 PUSH BC
 LD A,32
 RST $10
 LD A,8
 RST $10
 RST $10
 POP BC
 POP HL
 JR .l
.ch:
 CP 32
 JR C,.l
 LD C,A
 LD A,B
 CP 126
 JR NC,.l
 LD (HL),C
 INC HL
 INC B
 PUSH HL
 PUSH BC
 LD A,C
 RST $10
 POP BC
 POP HL
 JR .l
.end:
 PUSH BC
 LD A,32
 RST $10
 POP BC
 LD C,B
 LD B,0
 LD DE,bs_buf
 JP $2AB2
;;rt_ibeg
; start INPUT: clear lower screen and select it
rt_ibeg:
 CALL $0D6E
 LD A,1
 CALL $1601
 JP $0D4D
;;rt_iend
rt_iend:
 CALL $0D6E
 LD A,2
 JP $1601
;;rt_hdr
; build a tape header: name on calculator stack, A = type, HL = length, DE = start, BC = third word, bs_hdr+31 = command
rt_hdr:
 PUSH HL
 LD HL,bs_hdr
 LD (HL),A
 LD (bs_hdr+13),DE
 LD (bs_hdr+15),BC
 POP HL
 LD (bs_hdr+11),HL
 LD HL,bs_hdr+1
 LD A,10
.p:
 LD (HL),32
 INC HL
 DEC A
 JR NZ,.p
 CALL $2BF1
 LD A,B
 OR C
 JR NZ,.nm
 LD A,($5C74)
 OR A
 JR NZ,.any
 RST $08
 DEFB $0E
.any:
 LD A,255
 LD (bs_hdr+1),A
 RET
.nm:
 LD HL,10
 SBC HL,BC
 JR NC,.fit
 LD BC,10
.fit:
 EX DE,HL
 LD DE,bs_hdr+1
 LDIR
 RET
;;rt_tape
; run the ROM tape command in T_ADDR (0 save, 1 load, 2 verify) for the header, data at HL
rt_tape:
 LD IX,bs_hdr
 CALL $075A
 LD IY,$5C3A
 LD A,2
 JP $1601
;;rt_loada
; load or verify an array whose wanted header is in bs_hdr, data at HL
rt_loada:
 PUSH HL
.h:
 LD IX,bs_hdr+17
 LD DE,17
 XOR A
 SCF
 CALL $0556
 JR NC,.h
 LD HL,bs_hdr
 LD DE,bs_hdr+17
 LD A,(DE)
 CP (HL)
 JR NZ,.h
 INC HL
 INC DE
 LD A,(HL)
 INC A
 JR Z,.any
 LD B,10
.c:
 LD A,(DE)
 CP (HL)
 JR NZ,.h
 INC HL
 INC DE
 DJNZ .c
.any:
 LD HL,(bs_hdr+11)
 LD DE,(bs_hdr+28)
 OR A
 SBC HL,DE
 JR NZ,.err
 POP IX
 LD A,($5C74)
 CP 2
 LD A,$FF
 CALL $0556
 RET C
.err:
 RST $08
 DEFB $1A
;;rt_dos
; call +3DOS routine at IY with registers set up. ROM 2 and bank 7 are paged in around the call
rt_dos:
 PUSH AF
 PUSH BC
 DI
 LD A,($5B5C)
 LD (bs_dosb),A
 AND $E8
 OR 7
 LD BC,$7FFD
 LD ($5B5C),A
 OUT (C),A
 LD A,($5B67)
 LD (bs_dosb+1),A
 OR 4
 LD B,$1F
 LD ($5B67),A
 OUT (C),A
 EI
 POP BC
 POP AF
 CALL .go
 PUSH AF
 PUSH BC
 DI
 LD A,(bs_dosb)
 LD BC,$7FFD
 LD ($5B5C),A
 OUT (C),A
 LD A,(bs_dosb+1)
 LD B,$1F
 LD ($5B67),A
 OUT (C),A
 EI
 POP BC
 POP AF
 LD IY,$5C3A
 RET
.go:
 JP (IY)
;;rt_doserr
rt_doserr:
 RST $08
 DEFB $1A
;;rt_dosnm
; copy the string on the calculator stack to bs_name, ended with 255
rt_dosnm:
 CALL $2BF1
 LD HL,24
 OR A
 SBC HL,BC
 JR C,rt_doserr
 LD A,B
 OR C
 JR Z,rt_doserr
 EX DE,HL
 LD DE,bs_name
 LDIR
 LD A,255
 LD (DE),A
 RET
;;rt_dsave
; save to disk: name in bs_name, header fields in bs_hdr, data at HL
rt_dsave:
 PUSH HL
 LD HL,bs_name
 LD BC,$0003
 LD DE,$0104
 LD IY,$0106
 CALL rt_dos
 JR NC,rt_doserr
 LD B,0
 LD IY,$010F
 CALL .hdr
 POP HL
 LD BC,0
 LD DE,(bs_hdr+11)
 LD IY,$0115
 CALL rt_dos
 JP NC,rt_doserr
 LD B,0
 LD IY,$0109
 CALL rt_dos
 JP NC,rt_doserr
 RET
.hdr:
 CALL rt_dos
 LD A,7
 CALL rt_page
 LD A,(bs_hdr)
 LD (IX+0),A
 PUSH IX
 POP DE
 INC DE
 LD HL,bs_hdr+11
 LD BC,6
 LDIR
 LD A,(bs_dosb)
 JP rt_page
;;rt_dload
; load from disk: name in bs_name, HL = address or 0 for the saved one
rt_dload:
 PUSH HL
 LD HL,bs_name
 LD BC,$0001
 LD DE,$0001
 LD IY,$0106
 CALL rt_dos
 JP NC,rt_doserr
 LD B,0
 LD IY,$010F
 CALL rt_dos
 LD A,7
 CALL rt_page
 LD E,(IX+1)
 LD D,(IX+2)
 LD C,(IX+3)
 LD B,(IX+4)
 LD A,(bs_dosb)
 CALL rt_page
 POP HL
 LD A,H
 OR L
 JR NZ,.given
 LD H,B
 LD L,C
.given:
 LD BC,0
 LD IY,$0112
 CALL rt_dos
 JP NC,rt_doserr
 LD B,0
 LD IY,$0109
 CALL rt_dos
 JP NC,rt_doserr
 RET
;;rt_erase
rt_erase:
 LD HL,bs_name
 LD IY,$0124
 CALL rt_dos
 JP NC,rt_doserr
 RET
;;rt_move
; rename: old name on the stack below the new one
rt_move:
 CALL rt_dosnm
 LD HL,bs_name
 LD DE,bs_hdr
 LD BC,26
 LDIR
 CALL rt_dosnm
 LD HL,bs_hdr
 LD DE,bs_name
 LD IY,$0127
 CALL rt_dos
 JP NC,rt_doserr
 RET
;;rt_cat
; list the disk
rt_cat:
 LD HL,bs_cat
 LD DE,bs_cat+1
 LD BC,844
 LD (HL),0
 LDIR
 LD HL,bs_name
 LD DE,bs_cat
 LD BC,$4100
 LD IY,$011E
 CALL rt_dos
 JP NC,rt_doserr
 LD A,2
 CALL $1601
 DEC B
 RET Z
 LD HL,bs_cat+13
.f:
 PUSH BC
 LD B,11
.c:
 LD A,(HL)
 INC HL
 AND 127
 PUSH HL
 PUSH BC
 RST $10
 POP BC
 LD A,B
 CP 4
 LD A,46
 CALL Z,$0010
 POP HL
 DJNZ .c
 LD C,(HL)
 INC HL
 LD B,(HL)
 INC HL
 PUSH HL
 LD A,32
 RST $10
 CALL $2D2B
 CALL $2DE3
 LD A,75
 RST $10
 LD A,13
 RST $10
 POP HL
 POP BC
 DJNZ .f
 RET
;;rt_pixad
; screen address of pixel x=E, y=D (0 = top) in HL, bit number in A
rt_pixad:
 LD A,D
 AND 7
 OR $40
 LD H,A
 LD A,D
 RRA
 RRA
 RRA
 AND $18
 OR H
 LD H,A
 LD A,D
 RLA
 RLA
 AND $E0
 LD L,A
 LD A,E
 RRCA
 RRCA
 RRCA
 AND 31
 OR L
 LD L,A
 LD A,E
 AND 7
 RET
;;rt_sprite
; draw sprite HL at x=E, y=D with drawing opcode A (XOR (HL), OR (HL) or NOP), clipped right and bottom
rt_sprite:
 LD (.op1),A
 OR A
 JR NZ,.o
 LD A,$B6
.o:
 LD (.op2),A
 LD C,(HL)
 INC HL
 LD B,(HL)
 INC HL
 LD A,C
 LD (bs_spw),A
.row:
 LD A,D
 CP 192
 RET NC
 PUSH BC
 PUSH DE
 PUSH HL
 CALL rt_pixad
 EX DE,HL
 POP HL
 PUSH HL
 LD B,C
 LD C,A
.col:
 PUSH BC
 LD A,(HL)
 INC HL
 PUSH HL
 LD H,A
 LD L,0
 LD A,C
 OR A
 JR Z,.ns
 LD B,A
.sh:
 SRL H
 RR L
 DJNZ .sh
.ns:
 EX DE,HL
 LD A,D
.op1:
 XOR (HL)
 LD (HL),A
 INC L
 LD A,L
 AND 31
 JR Z,.clip
 LD A,E
 OR A
 JR Z,.nx
.op2:
 XOR (HL)
 LD (HL),A
.nx:
 EX DE,HL
 POP HL
 POP BC
 DJNZ .col
 JR .end
.clip:
 POP HL
 POP BC
.end:
 POP HL
 LD BC,(bs_spw)
 LD B,0
 ADD HL,BC
 POP DE
 POP BC
 INC D
 DJNZ .row
 RET
;;rt_map
; draw map HL with tile set DE at row B, column C
rt_map:
 PUSH DE
 EXX
 POP HL
 LD C,(HL)
 LD B,0
 INC HL
 PUSH HL
 EXX
 LD E,(HL)
 INC HL
 LD D,(HL)
 INC HL
 LD A,(HL)
 INC HL
 LD (bs_rle),A
 XOR A
 LD (bs_rle+1),A
.row:
 PUSH DE
 PUSH BC
.cell:
 LD A,(bs_rle)
 OR A
 LD A,(HL)
 JR Z,.raw
 LD A,(bs_rle+1)
 OR A
 JR NZ,.run
 LD A,(HL)
 INC HL
.run:
 DEC A
 LD (bs_rle+1),A
 LD A,(HL)
 JR NZ,.got
.raw:
 INC HL
.got:
 CALL .tile
 INC C
 DEC E
 JR NZ,.cell
 POP BC
 POP DE
 INC B
 DEC D
 JR NZ,.row
 POP HL
 RET
.tile:
; draw tile A at row B, column C; HL' = attributes, BC' = tile count
 PUSH HL
 PUSH DE
 PUSH BC
 PUSH AF
 LD A,B
 AND $18
 OR $40
 LD D,A
 LD A,B
 AND 7
 RRCA
 RRCA
 RRCA
 OR C
 LD E,A
 LD A,B
 RRCA
 RRCA
 RRCA
 AND 3
 OR $58
 LD B,A
 POP AF
 EXX
 PUSH HL
 PUSH HL
 LD E,A
 LD D,0
 ADD HL,DE
 LD A,(HL)
 POP HL
 ADD HL,BC
 EX DE,HL
 ADD HL,HL
 ADD HL,HL
 ADD HL,HL
 ADD HL,DE
 EX (SP),HL
 EXX
 LD H,B
 LD L,E
 CP 255
 JR Z,.na
 LD (HL),A
.na:
 POP HL
 LD B,8
.l:
 LD A,(HL)
 LD (DE),A
 INC HL
 INC D
 DJNZ .l
 POP BC
 POP DE
 POP HL
 RET
;;rt_play
; play a precompiled tune at HL: frames, then 11 AY registers (0-10); frames 0 = end
rt_play:
 LD A,(HL)
 INC HL
 OR A
 JR Z,.off
 PUSH AF
 LD E,0
 LD D,11
.r:
 LD BC,$FFFD
 OUT (C),E
 LD B,$BF
 LD A,(HL)
 INC HL
 OUT (C),A
 INC E
 DEC D
 JR NZ,.r
 POP BC
.w:
 HALT
 PUSH BC
 CALL $1F54
 POP BC
 JR NC,.stop
 DJNZ .w
 JR rt_play
.stop:
 CALL .off
 RST $08
 DEFB $14
.off:
 LD D,3
 LD E,8
.q:
 LD BC,$FFFD
 OUT (C),E
 LD B,$BF
 XOR A
 OUT (C),A
 INC E
 DEC D
 JR NZ,.q
 RET
""";
    static readonly Dictionary<string, string> Parts = Split();
    static Dictionary<string, string> Split() { var d = new Dictionary<string, string>(); foreach (var p in Source.Replace("\r", "").Split(";;").Skip(1)) { int n = p.IndexOf('\n'); d[p[..n].Trim()] = p[(n + 1)..].TrimEnd(); } return d; }
    public static readonly Regex Reference = new(@"\b(rt|bs)_[a-z0-9]+\b", RegexOptions.Compiled);

    /// <summary>Returns every routine and variable reachable from the generated code.</summary>
    public static (List<string> Code, List<string> Vars) Link(IEnumerable<string> code)
    {
        var need = new Queue<string>(); var seen = new HashSet<string>(); var vars = new List<string>(); var order = new List<string>();
        void Scan(string s) { foreach (Match m in Reference.Matches(s)) if (seen.Add(m.Value)) { if (Parts.ContainsKey(m.Value)) { need.Enqueue(m.Value); order.Add(m.Value); } else if (Variables.ContainsKey(m.Value)) vars.Add(m.Value); else throw new InvalidOperationException($"Unknown runtime symbol {m.Value}"); } }
        foreach (var l in code) Scan(StripComment(l)); while (need.Count > 0) foreach (var l in Parts[need.Dequeue()].Split('\n')) Scan(StripComment(l)); return (Parts.Keys.Where(k => seen.Contains(k)).Select(k => Parts[k]).ToList(), Variables.Keys.Where(vars.Contains).ToList());
    }
    static string StripComment(string l) { int i = l.IndexOf(';'); return i < 0 ? l : l[..i]; }
    public static IReadOnlyCollection<string> Names => Parts.Keys;
    /// <summary>Source of every routine, for recognising them in compiled programs.</summary>
    public static IReadOnlyDictionary<string, string> Routines => Parts;
}
